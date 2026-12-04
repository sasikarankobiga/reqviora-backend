using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

using Microsoft.Extensions.Configuration;

namespace Reqviora.Infrastructure.Services;

public static class ExternalAiPolicyConsent
{
    public static async Task<bool> HasCurrentAsync(ReqvioraDbContext db, IConfiguration config, Guid userId, CancellationToken ct)
    {
        var section = config.GetSection("Policies:external-ai");
        var version = section["Version"];
        var text = section["Text"];
        if (!section.GetValue<bool>("Published") || string.IsNullOrWhiteSpace(version) ||
            version.Length > 64 || string.IsNullOrWhiteSpace(text) || text.Length > 100000)
            return false;
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var target = JsonSerializer.Serialize(new[] { "external-ai", version, digest });
        var records = await db.AccountActionTokens.AsNoTracking().Where(x => x.UserId == userId &&
            x.TargetValue == target && x.ConsumedAt != null && (x.Purpose == AccountActionPurpose.PolicyAcceptance ||
                x.Purpose == AccountActionPurpose.ConsentWithdrawal)).ToArrayAsync(ct);
        return records.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Purpose)
            .FirstOrDefault()?.Purpose == AccountActionPurpose.PolicyAcceptance;
    }
}
