using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reqviora.Api.Features.ProjectWorkflow;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Api.Controllers;

[ApiController, Route("api/policies")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PoliciesController(ReqvioraDbContext db, IConfiguration config, TimeProvider clock) : ControllerBase
{
    public sealed record PolicyDocument(string Key, string Version, string Text, string Sha256);
    public sealed record PolicyDecision([Required, StringLength(40)] string Key,
        [Required, StringLength(64)] string Version,
        [Required, RegularExpression("^[a-fA-F0-9]{64}$")] string Sha256, bool Accepted);

    private static readonly string[] Keys = ["terms", "privacy", "external-ai"];

    private PolicyDocument[] Published() => Keys.Select(key =>
    {
        var section = config.GetSection("Policies:" + key);
        var version = section["Version"];
        var text = section["Text"];
        return section.GetValue<bool>("Published") && !string.IsNullOrWhiteSpace(version) &&
            version.Length <= 64 && !string.IsNullOrWhiteSpace(text) && text.Length <= 100000
            ? new PolicyDocument(key, version, text, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))))
            : null;
    }).OfType<PolicyDocument>().ToArray();

    [AllowAnonymous, HttpGet]
    public IActionResult List() => Ok(Published());

    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Status(CancellationToken ct)
    {
        var actor = ProjectApiAccess.RequireUserId(User);
        var records = await db.AccountActionTokens.AsNoTracking().Where(x => x.UserId == actor &&
            (x.Purpose == AccountActionPurpose.PolicyAcceptance || x.Purpose == AccountActionPurpose.ConsentWithdrawal))
            .ToArrayAsync(ct);
        return Ok(Published().Select(policy =>
        {
            var target = Target(policy);
            var last = records.Where(x => x.TargetValue == target)
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Purpose).FirstOrDefault();
            return new { policy.Key, policy.Version, policy.Sha256,
                accepted = last?.Purpose == AccountActionPurpose.PolicyAcceptance,
                decidedAt = last?.CreatedAt };
        }));
    }

    [Authorize, HttpPost("me")]
    public async Task<IActionResult> Decide(PolicyDecision request, CancellationToken ct)
    {
        var actor = ProjectApiAccess.RequireUserId(User);
        var policy = Published().SingleOrDefault(p => p.Key == request.Key &&
            p.Version == request.Version && string.Equals(p.Sha256, request.Sha256, StringComparison.OrdinalIgnoreCase));
        if (policy is null) return Conflict(new { code = "policy_version_unavailable" });
        if (!request.Accepted && policy.Key != "external-ai")
            return BadRequest(new { code = "required_policy_withdrawal_requires_account_process" });
        var now = clock.GetUtcNow();
        var item = new AccountActionToken
        {
            UserId = actor, Purpose = request.Accepted ? AccountActionPurpose.PolicyAcceptance :
                AccountActionPurpose.ConsentWithdrawal,
            TokenHash = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
            TargetValue = Target(policy), CreatedAt = now, ConsumedAt = now, ExpiresAt = now
        };
        // Consumed immediately: these immutable decision records are never authentication challenges.
        db.AccountActionTokens.Add(item);
        await db.SaveChangesAsync(ct);
        return Ok(new { policy.Key, policy.Version, policy.Sha256, accepted = request.Accepted, decidedAt = now });
    }

    private static string Target(PolicyDocument policy) => System.Text.Json.JsonSerializer.Serialize(
        new[] { policy.Key, policy.Version, policy.Sha256 });
}
