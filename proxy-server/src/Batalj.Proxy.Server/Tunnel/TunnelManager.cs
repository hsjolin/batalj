using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Batalj.Proxy.Server.Data;
using Batalj.Proxy.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace Batalj.Proxy.Server.Tunnel;

public class TunnelManager(IServiceScopeFactory scopeFactory, ILogger<TunnelManager> logger)
{
    private readonly ConcurrentDictionary<Guid, TunnelConnection> _connections = new();
    private int _roundRobinCounter;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    // Called when an RPi agent connects via WebSocket.
    public async Task HandleConnectionAsync(WebSocket webSocket, App app, CancellationToken ct)
    {
        TunnelConnection? connection = null;

        try
        {
            // First message must be a registration.
            var firstMessage = await ReceiveMessageAsync(webSocket, ct);
            var register = JsonSerializer.Deserialize<RegisterMessage>(firstMessage, JsonOptions);
            if (register?.Type != "register")
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Expected register message", ct);
                return;
            }

            // Upsert device record.
            Guid deviceId;
            using (var scope = scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ProxyDbContext>();
                var device = await db.Devices
                    .FirstOrDefaultAsync(d => d.AppId == app.Id && d.Hostname == register.Hostname, ct);

                if (device == null)
                {
                    device = new Device { AppId = app.Id, Hostname = register.Hostname };
                    db.Devices.Add(device);
                }

                device.LastSeen = DateTime.UtcNow;
                device.CurrentVersion = register.Version;
                await db.SaveChangesAsync(ct);
                deviceId = device.Id;
            }

            connection = new TunnelConnection
            {
                DeviceId = deviceId,
                AppId = app.Id,
                Hostname = register.Hostname,
                WebSocket = webSocket,
                Version = register.Version
            };

            _connections[deviceId] = connection;
            logger.LogInformation("Agent connected: {Hostname} (app={AppName}, device={DeviceId})", register.Hostname, app.Name, deviceId);

            // Receive loop: dispatch responses and status messages to waiting callers.
            await ReceiveLoopAsync(connection, ct);
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException ex) when (ex.WebSocketErrorCode == WebSocketError.ConnectionClosedPrematurely)
        {
            logger.LogInformation("Agent disconnected: {Hostname}", connection?.Hostname ?? "unknown");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error in agent connection");
        }
        finally
        {
            if (connection != null)
            {
                _connections.TryRemove(connection.DeviceId, out _);

                // Fail any pending requests.
                foreach (var tcs in connection.PendingRequests.Values)
                    tcs.TrySetCanceled();
                foreach (var tcs in connection.PendingStatus.Values)
                    tcs.TrySetCanceled();

                logger.LogInformation("Agent disconnected: {Hostname}", connection.Hostname);
            }
        }
    }

    // Forward an incoming HTTP request through a tunnel to one of the app's connected agents.
    public async Task ProxyRequestAsync(HttpContext httpContext, Guid appId)
    {
        var connection = PickConnection(appId);
        if (connection == null)
        {
            httpContext.Response.StatusCode = 502;
            await httpContext.Response.WriteAsync("No agents connected for this app.");
            return;
        }

        var requestId = Guid.NewGuid().ToString("N");

        // Read and encode the request body.
        string bodyBase64 = "";
        if (httpContext.Request.ContentLength > 0 || httpContext.Request.Headers.TransferEncoding.Count > 0)
        {
            using var ms = new MemoryStream();
            await httpContext.Request.Body.CopyToAsync(ms);
            bodyBase64 = Convert.ToBase64String(ms.ToArray());
        }

        var headers = httpContext.Request.Headers
            .Where(h => !h.Key.StartsWith(":"))
            .ToDictionary(h => h.Key, h => h.Value.ToString());

        var requestMessage = new HttpRequestMessage(
            requestId,
            httpContext.Request.Method,
            httpContext.Request.Path + httpContext.Request.QueryString,
            headers,
            bodyBase64);

        var tcs = new TaskCompletionSource<HttpResponseMessage>();
        connection.PendingRequests[requestId] = tcs;

        try
        {
            await connection.SendAsync(JsonSerializer.Serialize(requestMessage, JsonOptions));

            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            timeoutCts.Token.Register(() => tcs.TrySetCanceled());

            var response = await tcs.Task;

            httpContext.Response.StatusCode = response.Status;
            foreach (var (key, value) in response.Headers)
            {
                // Skip hop-by-hop headers.
                if (key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Connection", StringComparison.OrdinalIgnoreCase))
                    continue;

                httpContext.Response.Headers.TryAdd(key, value);
            }

            if (!string.IsNullOrEmpty(response.Body))
            {
                var responseBytes = Convert.FromBase64String(response.Body);
                await httpContext.Response.Body.WriteAsync(responseBytes);
            }
        }
        catch (OperationCanceledException)
        {
            httpContext.Response.StatusCode = 504;
            await httpContext.Response.WriteAsync("Gateway timeout.");
        }
        finally
        {
            connection.PendingRequests.TryRemove(requestId, out _);
        }
    }

    // Send a command to a specific device.
    public async Task<bool> SendCommandAsync(Guid deviceId, string command)
    {
        if (!_connections.TryGetValue(deviceId, out var connection))
            return false;

        var message = new CommandMessage(command);
        await connection.SendAsync(JsonSerializer.Serialize(message, JsonOptions));
        return true;
    }

    // Send a command to all connected devices for an app.
    public async Task BroadcastCommandAsync(Guid appId, string command)
    {
        var connections = _connections.Values.Where(c => c.AppId == appId && c.IsConnected);
        var message = JsonSerializer.Serialize(new CommandMessage(command), JsonOptions);
        foreach (var conn in connections)
            await conn.SendAsync(message);
    }

    public IEnumerable<TunnelConnection> GetConnections(Guid appId) =>
        _connections.Values.Where(c => c.AppId == appId && c.IsConnected);

    public bool IsConnected(Guid deviceId) =>
        _connections.TryGetValue(deviceId, out var c) && c.IsConnected;

    private TunnelConnection? PickConnection(Guid appId)
    {
        var available = _connections.Values
            .Where(c => c.AppId == appId && c.IsConnected)
            .ToList();

        if (available.Count == 0)
            return null;

        var index = Math.Abs(Interlocked.Increment(ref _roundRobinCounter)) % available.Count;
        return available[index];
    }

    private async Task ReceiveLoopAsync(TunnelConnection connection, CancellationToken ct)
    {
        while (connection.IsConnected && !ct.IsCancellationRequested)
        {
            string json;
            try
            {
                json = await ReceiveMessageAsync(connection.WebSocket, ct);
            }
            catch (WebSocketException)
            {
                break;
            }

            TunnelMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<TunnelMessage>(json, JsonOptions);
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Failed to deserialize message from {Hostname}", connection.Hostname);
                continue;
            }

            if (message == null) continue;

            switch (message.Type)
            {
                case "http_response":
                    var httpResponse = JsonSerializer.Deserialize<HttpResponseMessage>(json, JsonOptions);
                    if (httpResponse != null && connection.PendingRequests.TryGetValue(httpResponse.Id, out var tcs))
                        tcs.TrySetResult(httpResponse);
                    break;

                case "status_response":
                    var statusResponse = JsonSerializer.Deserialize<StatusResponseMessage>(json, JsonOptions);
                    if (statusResponse != null)
                    {
                        // Update version info in DB.
                        _ = Task.Run(async () =>
                        {
                            using var scope = scopeFactory.CreateScope();
                            var db = scope.ServiceProvider.GetRequiredService<ProxyDbContext>();
                            var device = await db.Devices.FindAsync(connection.DeviceId);
                            if (device != null)
                            {
                                device.CurrentVersion = statusResponse.Version;
                                device.LastSeen = DateTime.UtcNow;
                                await db.SaveChangesAsync();
                            }
                        });

                        foreach (var tcs2 in connection.PendingStatus.Values)
                            tcs2.TrySetResult(statusResponse);
                        connection.PendingStatus.Clear();
                    }
                    break;

                default:
                    logger.LogDebug("Unhandled message type '{Type}' from {Hostname}", message.Type, connection.Hostname);
                    break;
            }
        }
    }

    private static async Task<string> ReceiveMessageAsync(WebSocket webSocket, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        WebSocketReceiveResult result;

        do
        {
            result = await webSocket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
                throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely);

            ms.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
