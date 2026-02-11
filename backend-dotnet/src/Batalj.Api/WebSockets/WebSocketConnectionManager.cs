using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Batalj.Api.Models;

namespace Batalj.Api.WebSockets;

public class WebSocketConnectionManager
{
    private readonly ConcurrentDictionary<WebSocket, WebSocketConnection> _connections = new();
    private readonly ILogger<WebSocketConnectionManager> _logger;

    public WebSocketConnectionManager(ILogger<WebSocketConnectionManager> logger)
    {
        _logger = logger;
    }

    public void AddConnection(WebSocket socket, Group group)
    {
        var connection = new WebSocketConnection
        {
            Socket = socket,
            Group = group
        };
        _connections[socket] = connection;
        _logger.LogInformation("WebSocket connection added for group {GroupName}. Total connections: {Count}",
            group.Name, _connections.Count);
    }

    public void RemoveConnection(WebSocket socket)
    {
        if (_connections.TryRemove(socket, out var connection))
        {
            _logger.LogInformation("WebSocket connection removed for group {GroupName}. Total connections: {Count}",
                connection.Group.Name, _connections.Count);
        }
    }

    public async Task BroadcastToGroupAsync(DataUpdatedContext context)
    {
        var message = JsonSerializer.Serialize(context);
        var bytes = Encoding.UTF8.GetBytes(message);
        var segment = new ArraySegment<byte>(bytes);

        var groupConnections = _connections.Values
            .Where(c => c.Group.Id == context.GroupId && c.Socket.State == WebSocketState.Open)
            .ToList();

        _logger.LogInformation("Message of type '{Type}' received. Distributing to {Count} clients",
            context.Type, groupConnections.Count);

        foreach (var connection in groupConnections)
        {
            try
            {
                await connection.Socket.SendAsync(segment, WebSocketMessageType.Text, true, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending WebSocket message");
            }
        }
    }

    public void CloseAllConnections()
    {
        _logger.LogInformation("WebSocket server is shutting down...");
        _logger.LogInformation("Closing connection for {Count} clients...", _connections.Count);

        foreach (var connection in _connections.Values)
        {
            try
            {
                if (connection.Socket.State == WebSocketState.Open)
                {
                    connection.Socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server shutting down", CancellationToken.None)
                        .GetAwaiter().GetResult();
                }
            }
            catch { }
        }

        _connections.Clear();
        _logger.LogInformation("WebSocket server is shutting down... DONE");
    }

    private class WebSocketConnection
    {
        public WebSocket Socket { get; set; } = null!;
        public Group Group { get; set; } = null!;
    }
}
