using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Controllers;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Middleware;

public sealed class AiUsageContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (action is null || context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
            !Guid.TryParse(context.Request.RouteValues["projectId"]?.ToString(), out var projectId))
        {
            await next(context);
            return;
        }

        using var scope = new AiUsageContext(userId, projectId, Guid.NewGuid(),
            action.ControllerName + "." + action.ActionName).Enter();
        await next(context);
    }
}
