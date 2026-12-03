using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public static class PrivacyRetention
{
    public static Task<int> ExpirePackagesAsync(ReqvioraDbContext db, long now, CancellationToken ct,
        Guid? actor = null)
    {
        var expired = db.PrivacyRequests.Where(x => x.Kind == PrivacyRequestKind.Export &&
            x.State == PrivacyRequestState.Ready && x.ExpiresUnix <= now);
        if (actor.HasValue) expired = expired.Where(x => x.UserId == actor.Value);
        return expired.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.State, PrivacyRequestState.Expired)
            .SetProperty(x => x.Package, (byte[]?)null)
            .SetProperty(x => x.ChangedUnix, now)
            .SetProperty(x => x.Slot, x => x.Id)
            .SetProperty(x => x.Revision, Guid.NewGuid()), ct);
    }
}
