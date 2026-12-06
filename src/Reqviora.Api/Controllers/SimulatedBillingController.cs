using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Application.Features.Billing;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Controllers;

[ApiController, Authorize, Route("api/projects/{projectId:guid}/billing/simulated-checkout")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SimulatedBillingController(SimulatedBillingService billing) : ControllerBase
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SimulatedCheckoutRequest(Guid AttemptId, [Required, StringLength(16)] string TestCard);

    [HttpPost]
    public Task<PaymentHistoryItem> Checkout(Guid projectId, SimulatedCheckoutRequest request, CancellationToken ct) =>
        billing.CheckoutAsync(projectId, ProjectApiAccess.RequireUserId(User), request.AttemptId, request.TestCard, ct);
}
