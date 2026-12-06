using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Reqviora.Api.Controllers;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Features.Billing;

/// <summary>Applies the owner quota to project authoring, AI, approval, export and MCP.
/// Project creation and billing endpoints remain reachable so a locked project can be paid for.
/// Controller authorization remains authoritative.</summary>
public sealed class ProjectQuotaGateFilter(ReqvioraDbContext db,
    IConfiguration configuration, IWebHostEnvironment environment) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!configuration.GetValue("Billing:TwoFreeProjectsEnabled", false) ||
            context.ActionDescriptor is not ControllerActionDescriptor action)
        {
            await next();
            return;
        }

        var controller = action.ControllerName;
        if (controller is "Billing" or "SimulatedBilling" or "ProjectQuota" or "ProjectRefund" or "ProjectPaymentHistory"
            or "ProjectMembers" or "ProjectInvitations" or "ProjectMcpGrants")
        {
            await next();
            return;
        }

        var projectId = Guid.Empty;
        if (context.ActionArguments.TryGetValue("projectId", out var value) && value is Guid id)
            projectId = id;
        else if (controller == "Projects" &&
                 context.ActionArguments.TryGetValue("id", out value) && value is Guid routeId)
            projectId = routeId;
        else if (context.ActionArguments.TryGetValue("request", out value))
        {
            if (value is AIJobsController.CreateAiJob ai) projectId = ai.ProjectId;
            else if (value is AIJobsController.CreateBuilderAssistJob builder) projectId = builder.ProjectId;
            else if (value is McpV1Controller.ToolCallRequest mcp) projectId = mcp.ProjectId;
        }

        var method = context.HttpContext.Request.Method;
        if (projectId == Guid.Empty ||
            ((HttpMethods.IsGet(method) || HttpMethods.IsHead(method)) && controller != "Exports"))
        {
            await next();
            return;
        }

        // No production activation with sandbox credentials.
        if (!environment.IsDevelopment() && configuration.GetValue("Billing:Sandbox", true))
        {
            context.Result = new ObjectResult(new { code = "billing_enforcement_unavailable" })
                { StatusCode = 503 };
            return;
        }

        var actorId = ProjectApiAccess.RequireUserId(context.HttpContext.User);
        var access = await ProjectQuota.ReadAccessAsync(db, projectId, actorId,
            context.HttpContext.RequestAborted,
            includeSimulated: configuration.GetValue<bool>("Billing:SimulatedCheckoutEnabled"));
        if (access is null)
        {
            context.Result = new NotFoundResult();
            return;
        }
        if (access.PaymentRequired)
        {
            context.Result = new ObjectResult(new { code = "project_payment_required", projectId,
                projectNumber = access.ProjectNumber, freeProjectLimit = ProjectQuota.FreeLimit })
                { StatusCode = 402 };
            return;
        }
        await next();
    }
}
