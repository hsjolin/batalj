using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace Batalj.Proxy.Server.Tunnel;

public class TunnelConnection
{
    public required Guid DeviceId { get; init; }
    public required Guid AppId { get; init; }
    public required string Hostname { get; init; }
    public required WebSocket WebSocket { get; init; }
    public string? Version { get; set; }

    public bool IsConnected => WebSocket.State == WebSocketState.Open;

    // Pending HTTP requests waiting for a response from the agent, keyed by request ID.
    public ConcurrentDictionary<string, TaskCompletionSource<HttpResponseMessage>> PendingRequests { get; } = new();

    // Pending status requests
    public ConcurrentDictionary<string, TaskCompletionSource<StatusResponseMessage>> PendingStatus { get; } = new();

    // Serialize sends since WebSocket.SendAsync is not thread-safe for concurrent callers.
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public async Task SendAsync(string json, CancellationToken ct = default)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        await _sendLock.WaitAsync(ct);
        try
        {
            await WebSocket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }
}
