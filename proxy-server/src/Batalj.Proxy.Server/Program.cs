using Batalj.Proxy.Server.Data;
using Batalj.Proxy.Server.Models;
using Batalj.Proxy.Server.Tunnel;
using Batalj.Proxy.Server.Vpn;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var dbPath = Environment.GetEnvironmentVariable("DATABASE_PATH") ?? "proxy.db";
builder.Services.AddDbContext<ProxyDbContext>(opt =>
    opt.UseSqlite($"Data Source={dbPath}"));

builder.Services.AddSingleton<TunnelManager>();
builder.Services.AddSingleton<DockerSocketClient>();
builder.Services.AddSingleton<VpnProvisioningService>();
builder.Services.Configure<VpnSettings>(builder.Configuration.GetSection("Vpn"));

var app = builder.Build();

// Ensure DB is created/migrated on startup.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ProxyDbContext>();
    db.Database.EnsureCreated();
}

app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

// ─── Tunnel endpoint (legacy, replaced by VPN in a coming step) ────────────
app.Map("/tunnel", async (HttpContext context, TunnelManager tunnelManager, ProxyDbContext db) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    var token = ParseBearerToken(context);
    if (token == null)
    {
        context.Response.StatusCode = 401;
        return;
    }

    var tunnelApp = await db.Apps.FirstOrDefaultAsync(a => a.Token == token);
    if (tunnelApp == null)
    {
        context.Response.StatusCode = 401;
        return;
    }

    var webSocket = await context.WebSockets.AcceptWebSocketAsync();
    await tunnelManager.HandleConnectionAsync(webSocket, tunnelApp, context.RequestAborted);
});

// ─── Admin API ─────────────────────────────────────────────────────────────
var admin = app.MapGroup("/admin/api").AddEndpointFilter(AdminAuthFilter);

admin.MapGet("/apps", async (ProxyDbContext db) =>
    await db.Apps.Select(a => new
    {
        a.Id, a.Name, a.Domain, a.CreatedAt,
        a.WgSubnet, a.WgListenPort, a.WgServerPublicKey
    }).ToListAsync());

admin.MapPost("/apps", async (CreateAppRequest req, VpnProvisioningService vpn) =>
{
    try
    {
        var created = await vpn.CreateAppAsync(req.Name, req.Domain);
        return Results.Ok(new
        {
            created.Id, created.Name, created.Domain, created.Token, created.CreatedAt,
            created.WgSubnet, created.WgListenPort, created.WgServerPublicKey
        });
    }
    catch (DbUpdateException)
    {
        return Results.Json(new { error = "An app with this domain already exists" }, statusCode: 409);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Problem(ex.Message, statusCode: 500);
    }
});

admin.MapDelete("/apps/{id:guid}", async (Guid id, VpnProvisioningService vpn) =>
{
    var removed = await vpn.RemoveAppAsync(id);
    return removed ? Results.NoContent() : Results.NotFound();
});

admin.MapGet("/apps/{id:guid}/devices", async (Guid id, ProxyDbContext db, TunnelManager tunnelManager) =>
{
    var devices = await db.Devices
        .Where(d => d.AppId == id)
        .Select(d => new
        {
            d.Id, d.Hostname, d.LastSeen, d.CurrentVersion, d.VpnIp,
            Connected = tunnelManager.IsConnected(d.Id)
        })
        .ToListAsync();

    return Results.Ok(devices);
});

// Register a device (RPi) in an app's VPN. Called by the setup script /
// admin UI. Authorized either by the admin key or by the app's token.
admin.MapPost("/apps/{appId:guid}/devices",
    async (Guid appId, RegisterDeviceRequest req, HttpContext ctx, ProxyDbContext db, VpnProvisioningService vpn) =>
    {
        var app = await db.Apps.FindAsync(appId);
        if (app == null) return Results.NotFound();

        if (!IsAdminAuthorized(ctx) && !HasAppToken(ctx, app.Token))
        {
            return Results.Json(new { error = "Unauthorized" }, statusCode: 401);
        }

        if (string.IsNullOrWhiteSpace(req.Hostname) || string.IsNullOrWhiteSpace(req.WgPublicKey))
        {
            return Results.Json(new { error = "Hostname and WgPublicKey are required" }, statusCode: 400);
        }

        // WireGuard public keys are base64-encoded 32-byte values.
        try
        {
            if (Convert.FromBase64String(req.WgPublicKey).Length != 32)
            {
                throw new FormatException();
            }
        }
        catch (FormatException)
        {
            return Results.Json(new { error = "WgPublicKey is not a valid WireGuard public key" }, statusCode: 400);
        }

        try
        {
            var (device, clientConfig) = await vpn.RegisterDeviceAsync(
                appId, req.Hostname, req.WgPublicKey, req.Version);
            return Results.Ok(new { device.Id, device.Hostname, device.VpnIp, ClientConfig = clientConfig });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(ex.Message, statusCode: 500);
        }
    });

// Remove a device: revokes its WireGuard peer and frees its VPN IP.
admin.MapDelete("/apps/{appId:guid}/devices/{deviceId:guid}",
    async (Guid appId, Guid deviceId, HttpContext ctx, ProxyDbContext db, VpnProvisioningService vpn) =>
    {
        var app = await db.Apps.FindAsync(appId);
        if (app == null) return Results.NotFound();

        if (!IsAdminAuthorized(ctx) && !HasAppToken(ctx, app.Token))
        {
            return Results.Json(new { error = "Unauthorized" }, statusCode: 401);
        }

        var removed = await vpn.RemoveDeviceAsync(appId, deviceId);
        return removed ? Results.NoContent() : Results.NotFound();
    });

admin.MapPost("/apps/{appId:guid}/devices/{deviceId:guid}/command",
    async (Guid appId, Guid deviceId, SendCommandRequest req, TunnelManager tunnelManager) =>
    {
        var sent = await tunnelManager.SendCommandAsync(deviceId, req.Command);
        return sent ? Results.Ok() : Results.Problem("Device not connected.", statusCode: 502);
    });

admin.MapPost("/apps/{appId:guid}/command",
    async (Guid appId, SendCommandRequest req, TunnelManager tunnelManager) =>
    {
        await tunnelManager.BroadcastCommandAsync(appId, req.Command);
        return Results.Ok();
    });

// ─── Public proxy (catch-all) ───────────────────────────────────────────────
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/admin") ||
        context.Request.Path.StartsWithSegments("/tunnel"))
    {
        await next();
        return;
    }

    var host = context.Request.Host.Host;
    var tunnelManager = context.RequestServices.GetRequiredService<TunnelManager>();
    var db = context.RequestServices.GetRequiredService<ProxyDbContext>();

    var matchedApp = await db.Apps.FirstOrDefaultAsync(a => a.Domain == host);
    if (matchedApp == null)
    {
        await next();
        return;
    }

    await tunnelManager.ProxyRequestAsync(context, matchedApp.Id);
});

app.Run();

// ─── Helpers ───────────────────────────────────────────────────────────────
static string? ParseBearerToken(HttpContext ctx)
{
    var auth = ctx.Request.Headers.Authorization.ToString();
    if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        return auth["Bearer ".Length..].Trim();
    // Also support ?token= query param for WebSocket clients that can't set headers.
    return ctx.Request.Query["token"].FirstOrDefault();
}

static bool IsAdminAuthorized(HttpContext ctx)
{
    var adminKey = Environment.GetEnvironmentVariable("ADMIN_KEY");
    if (string.IsNullOrEmpty(adminKey)) return true; // No key configured = open (dev mode)
    return ctx.Request.Headers["X-Admin-Key"].ToString() == adminKey;
}

static bool HasAppToken(HttpContext ctx, string appToken) =>
    ctx.Request.Headers.Authorization.ToString() == $"Bearer {appToken}";

static async ValueTask<object?> AdminAuthFilter(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
{
    // Endpoints that additionally accept the app token handle their own
    // authorization after resolving the app; the admin key always passes.
    if (IsAdminAuthorized(ctx.HttpContext))
    {
        return await next(ctx);
    }

    // Device endpoints under /apps/{appId}/devices accept the app token.
    if (ctx.HttpContext.Request.Method == "POST" &&
        ctx.HttpContext.Request.Path.StartsWithSegments("/admin/api/apps") &&
        ctx.HttpContext.Request.Path.ToString().EndsWith("/devices"))
    {
        return await next(ctx);
    }

    if (ctx.HttpContext.Request.Method == "DELETE" &&
        ctx.HttpContext.Request.Path.StartsWithSegments("/admin/api/apps") &&
        ctx.HttpContext.Request.Path.ToString().Contains("/devices/"))
    {
        return await next(ctx);
    }

    return Results.Json(new { error = "Unauthorized" }, statusCode: 401);
}

record CreateAppRequest(string Name, string Domain);
record RegisterDeviceRequest(string Hostname, string WgPublicKey, string? Version);
record SendCommandRequest(string Command);
