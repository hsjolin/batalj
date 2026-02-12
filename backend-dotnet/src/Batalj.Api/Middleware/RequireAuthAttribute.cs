using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Batalj.Api.Middleware;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class RequireAuthAttribute : ActionFilterAttribute
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Skip auth if [AllowAnonymous] is present on the action
        var hasAllowAnonymous = context.ActionDescriptor.EndpointMetadata
            .Any(m => m is AllowAnonymousAttribute);

        if (hasAllowAnonymous)
        {
            await next();
            return;
        }

        var group = context.HttpContext.GetCurrentGroup();
        if (group == null)
        {
            context.Result = new UnauthorizedObjectResult(new { error = "Not authenticated" });
            return;
        }

        await next();
    }
}
