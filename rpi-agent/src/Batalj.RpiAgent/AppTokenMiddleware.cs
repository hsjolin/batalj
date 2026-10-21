namespace Batalj.RpiAgent;

/// <summary>
/// Requires the X-App-Token header on /status and /command. The agent is
/// only reachable over the VPN, but the token still guards against other
/// devices within the same customer VPN.
/// </summary>
public class AppTokenMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AgentConfig config)
    {
        var path = context.Request.Path;
        if (path == "/status" || path == "/command")
        {
            var token = context.Request.Headers["X-App-Token"].ToString();
            if (token != config.Proxy.Token)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
        }

        await next(context);
    }
}
