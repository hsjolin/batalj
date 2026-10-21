using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Batalj.RpiAgent;

public class TunnelClient(AgentConfig config, ILogger<TunnelClient> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient = new()
    {
        BaseAddress = new Uri(config.LocalAppUrl),
        Timeout = TimeSpan.FromSeconds(30)
    };

    public async Task RunAsync(CancellationToken ct)
    {
        var delay = TimeSpan.FromSeconds(1);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConnectAndRunAsync(ct);
                delay = TimeSpan.FromSeconds(1); // Reset backoff on clean disconnect.
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Connection lost. Reconnecting in {Delay}s...", delay.TotalSeconds);
            }

            await Task.Delay(delay, ct);
            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 60));
        }
    }

    private async Task ConnectAndRunAsync(CancellationToken ct)
    {
        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Authorization", $"Bearer {config.Proxy.Token}");

        var uri = new Uri(config.Proxy.Url);
        logger.LogInformation("Connecting to {Uri}...", uri);
        await ws.ConnectAsync(uri, ct);
        logger.LogInformation("Connected.");

        // Send registration message.
        var hostname = Environment.MachineName;
        var version = await DockerManager.GetCurrentVersionAsync();
        await SendAsync(ws, new
        {
            type = "register",
            hostname,
            version
        }, ct);

        // Receive loop.
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var json = await ReceiveMessageAsync(ws, ct);
            if (json == null) break;

            _ = Task.Run(() => HandleMessageAsync(ws, json, ct), ct);
        }
    }

    private async Task HandleMessageAsync(ClientWebSocket ws, string json, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var type = doc.RootElement.GetProperty("type").GetString();

            switch (type)
            {
                case "http_request":
                    await HandleHttpRequestAsync(ws, doc.RootElement, ct);
                    break;

                case "command":
                    var command = doc.RootElement.GetProperty("command").GetString();
                    await HandleCommandAsync(ws, command, ct);
                    break;

                default:
                    logger.LogDebug("Unhandled message type: {Type}", type);
                    break;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error handling message");
        }
    }

    private async Task HandleHttpRequestAsync(ClientWebSocket ws, JsonElement el, CancellationToken ct)
    {
        var id = el.GetProperty("id").GetString()!;
        var method = el.GetProperty("method").GetString()!;
        var path = el.GetProperty("path").GetString()!;
        var headersEl = el.GetProperty("headers");
        var bodyBase64 = el.GetProperty("body").GetString() ?? "";

        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);

            if (!string.IsNullOrEmpty(bodyBase64))
            {
                var bodyBytes = Convert.FromBase64String(bodyBase64);
                request.Content = new ByteArrayContent(bodyBytes);
            }

            foreach (var header in headersEl.EnumerateObject())
            {
                // Skip host header – HttpClient sets this automatically.
                if (header.Name.Equals("Host", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString()))
                    request.Content?.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString());
            }

            using var response = await _httpClient.SendAsync(request, ct);
            var responseBytes = await response.Content.ReadAsByteArrayAsync(ct);

            var responseHeaders = response.Headers
                .Concat(response.Content.Headers)
                .ToDictionary(h => h.Key, h => string.Join(", ", h.Value));

            await SendAsync(ws, new
            {
                type = "http_response",
                id,
                status = (int)response.StatusCode,
                headers = responseHeaders,
                body = Convert.ToBase64String(responseBytes)
            }, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error forwarding HTTP request {Id}", id);
            await SendAsync(ws, new
            {
                type = "http_response",
                id,
                status = 502,
                headers = new Dictionary<string, string>(),
                body = ""
            }, ct);
        }
    }

    private async Task HandleCommandAsync(ClientWebSocket ws, string? command, CancellationToken ct)
    {
        logger.LogInformation("Received command: {Command}", command);
        switch (command)
        {
            case "pull_update":
                var result = await DockerManager.PullAndUpdateAsync();
                logger.LogInformation("Update result: {Result}", result);
                break;

            case "restart":
                await DockerManager.RestartAsync();
                break;

            case "status":
                var containers = await DockerManager.GetContainerStatusAsync();
                var version = await DockerManager.GetCurrentVersionAsync();
                await SendAsync(ws, new
                {
                    type = "status_response",
                    hostname = Environment.MachineName,
                    version,
                    containers
                }, ct);
                break;

            default:
                logger.LogWarning("Unknown command: {Command}", command);
                break;
        }
    }

    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private async Task SendAsync(ClientWebSocket ws, object message, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);

        await _sendLock.WaitAsync(ct);
        try
        {
            await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private static async Task<string?> ReceiveMessageAsync(ClientWebSocket ws, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        WebSocketReceiveResult result;

        do
        {
            result = await ws.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;

            ms.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
