using Batalj.Api.Models;
using Batalj.Api.Services;

namespace Batalj.Api.Middleware;

public class CookieAuthMiddleware
{
    private readonly RequestDelegate _next;
    private const string CookieName = "x-auth-token";
    private const string CurrentGroupKey = "CurrentGroup";

    public CookieAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, GroupService groupService)
    {
        // Try to authenticate if cookie exists
        if (context.Request.Cookies.TryGetValue(CookieName, out var groupId) && !string.IsNullOrEmpty(groupId))
        {
            var group = await groupService.GetByIdAsync(groupId);
            if (group != null)
            {
                context.Items[CurrentGroupKey] = group;
            }
        }

        await _next(context);
    }

    public static Group? GetCurrentGroup(HttpContext context)
    {
        return context.Items.TryGetValue(CurrentGroupKey, out var group) ? group as Group : null;
    }

    public static void SetCurrentGroup(HttpContext context, Group group)
    {
        context.Items[CurrentGroupKey] = group;
    }
}

public static class AuthExtensions
{
    private const string CookieName = "x-auth-token";

    public static void SetAuthCookie(this HttpResponse response, string groupId)
    {
        response.Cookies.Append(CookieName, groupId, new CookieOptions
        {
            HttpOnly = true,
            MaxAge = TimeSpan.FromDays(30),
            SameSite = SameSiteMode.Lax
        });
    }

    public static void ClearAuthCookie(this HttpResponse response)
    {
        response.Cookies.Delete(CookieName);
    }

    public static Group? GetCurrentGroup(this HttpContext context)
    {
        return CookieAuthMiddleware.GetCurrentGroup(context);
    }

    public static Group RequireCurrentGroup(this HttpContext context)
    {
        return CookieAuthMiddleware.GetCurrentGroup(context)
            ?? throw new UnauthorizedAccessException("Not authenticated");
    }
}

public class RequireAuthAttribute : Attribute { }

public class RequireAuthFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var group = context.HttpContext.GetCurrentGroup();
        if (group == null)
        {
            return Results.Json(new { error = "Not authenticated" }, statusCode: 401);
        }
        return await next(context);
    }
}
