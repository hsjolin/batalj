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
