using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Api.Features.Authentication;

public static class ExternalAiConsent
{
    public static Task<bool> HasCurrentAsync(ReqvioraDbContext db, IConfiguration config, Guid userId, CancellationToken ct) =>
        ExternalAiPolicyConsent.HasCurrentAsync(db, config, userId, ct);
}
