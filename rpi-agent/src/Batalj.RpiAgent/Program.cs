using Batalj.RpiAgent;

var configPath = args.FirstOrDefault()
                 ?? Environment.GetEnvironmentVariable("BATALJ_CONFIG")
                 ?? "/etc/batalj/config.json";
var config = AgentConfig.Load(configPath);

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o => o.TimestampFormat = "[HH:mm:ss] ");

builder.Services.AddSingleton(config);
builder.Services.AddHostedService<VpnSupervisor>();
builder.Services.AddHostedService<StatusReporter>();
builder.Services.AddHostedService<MongoSyncService>();

var app = builder.Build();

// Listen on all interfaces so the agent is reachable from the proxy
// over the VPN. The host firewall should block other networks.
app.Urls.Add($"http://0.0.0.0:{config.AgentPort}");

app.UseMiddleware<AppTokenMiddleware>();

// ─── Agent API (called by the proxy over the VPN) ──────────────────────────
app.MapGet("/status", async () =>
{
    var containers = await SafeAsync(() => DockerManager.GetContainerStatusAsync(), new List<string>());
    return Results.Ok(new
    {
        hostname = Environment.MachineName,
        version = AgentInfo.Version,
        localAppUrl = config.LocalAppUrl,
        containers
    });
});

app.MapPost("/command", async (CommandRequest req) =>
{
    var result = req.Command switch
    {
        "pull_update" => await SafeAsync(() => DockerManager.PullAndUpdateAsync(), "failed"),
        "restart" => await SafeAsync(() => DockerManager.RestartAsync(), "failed"),
        "status" => string.Join('\n', await SafeAsync(
            () => DockerManager.GetContainerStatusAsync(), new List<string>())),
        _ => $"Unknown command: {req.Command}"
    };

    return Results.Ok(new { result });
});

await app.RunAsync();

static async Task<T> SafeAsync<T>(Func<Task<T>> action, T fallback)
{
    try { return await action(); }
    catch { return fallback; }
}

record CommandRequest(string Command);
