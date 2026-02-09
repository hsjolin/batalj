using System.Net.WebSockets;
using Batalj.Api.Services;

namespace Batalj.Api.WebSockets;

public static class WebSocketHandler
{
    public static void MapWebSocketEndpoint(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/ws"))
            {
                if (context.WebSockets.IsWebSocketRequest)
                {
                    var groupSlug = context.Request.Path.Value?.TrimStart('/').Replace("ws/", "");

                    if (string.IsNullOrEmpty(groupSlug))
                    {
                        context.Response.StatusCode = 400;
                        return;
                    }

                    var groupService = context.RequestServices.GetRequiredService<GroupService>();
                    var connectionManager = context.RequestServices.GetRequiredService<WebSocketConnectionManager>();
                    var logger = context.RequestServices.GetRequiredService<ILogger<WebSocketConnectionManager>>();

                    var group = await groupService.GetBySlugAsync(groupSlug);
                    if (group == null)
                    {
                        context.Response.StatusCode = 404;
                        return;
                    }

                    logger.LogInformation("Upgrade for group {GroupName}", group.Name);

                    using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
                    connectionManager.AddConnection(webSocket, group);

                    try
                    {
                        await HandleWebSocketAsync(webSocket, logger);
                    }
                    finally
                    {
                        connectionManager.RemoveConnection(webSocket);
                    }
                }
                else
                {
                    context.Response.StatusCode = 400;
                }
            }
            else
            {
                await next();
            }
        });
    }

    private static async Task HandleWebSocketAsync(WebSocket webSocket, ILogger logger)
    {
        var buffer = new byte[1024 * 4];

        while (webSocket.State == WebSocketState.Open)
        {
            try
            {
                var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await webSocket.CloseAsync(
                        result.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                        result.CloseStatusDescription,
                        CancellationToken.None);
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    var message = System.Text.Encoding.UTF8.GetString(buffer, 0, result.Count);
                    logger.LogDebug("Received message: {Message}", message);
                    // Just log messages, no response needed (matching Node.js behavior)
                }
            }
            catch (WebSocketException ex)
            {
                logger.LogError(ex, "WebSocket error");
                break;
            }
        }
    }
}
