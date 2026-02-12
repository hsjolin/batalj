using Batalj.Api.Models;

namespace Batalj.Api.Middleware;

public static class AuthExtensions
{
    public const string CookieName = "x-auth-token";

    public const string CurrentGroupKey = "CurrentGroup";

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
