using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed record StorageInspectionItem(string ObjectId, DateTimeOffset ModifiedAt, string State,
    DateTimeOffset? FirstObservedAt, DateTimeOffset? ReviewDueAt);
public sealed record StorageInspectionReport(DateOnly Day, string Scope, bool Truncated, int Ignored,
    bool QuarantineRecorded, bool DeletionEnabled, StorageInspectionItem[] Objects);
public sealed record StorageInspectionReviewPage(StorageInspectionReport Inspection, string? NextCursor);
public sealed record StorageQuarantineHistory(string ObjectId, string Scope, DateOnly Day, string Version,
    DateTimeOffset FirstObservedAt, bool Protected, StorageQuarantineEvent[] Events);
public sealed record StorageQuarantineEvent(Guid Id, Guid ActorId, DateTimeOffset OccurredAt,
    string Version, DateTimeOffset FirstObservedAt, bool Protected, string? PreviousVersion,
    DateTimeOffset? PreviousFirstObservedAt, bool? PreviouslyProtected);

public sealed class StorageOrphanReview(ReqvioraDbContext db, IPrivateObjectInventory inventory,
    IConfiguration configuration, TimeProvider clock, IDataProtectionProvider protection)
{
    private const string AuditPath = "/internal/storage/orphan/";

    public async Task<StorageInspectionReport> InspectAsync(DateOnly day, bool record, Guid actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        ValidateDay(day, now);
        var page = await inventory.ListAsync(day, ct);
        return await ReviewAsync(day, page, record, actor, now, ct);
    }

    public async Task<StorageInspectionReviewPage> InspectPageAsync(DateOnly day, bool record, int pageSize,
        string? token, Guid actor, CancellationToken ct)
    {
        if (pageSize is < 1 or > 250) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var now = clock.GetUtcNow();
        ValidateDay(day, now);
        var scope = inventory.InventoryScope;
        var cursor = token is null ? null : StorageInspectionCursor.Read(protection, token, actor, day, scope, pageSize, record, now);
        var page = await inventory.ListPageAsync(day, pageSize, cursor?.Continuation, ct);
        var last = cursor?.LastKey;
        foreach (var entry in page.Objects)
        {
            if (last is not null && StringComparer.Ordinal.Compare(entry.Key, last) <= 0)
                throw new InvalidDataException("Storage inventory repeated or reordered an object.");
            last = entry.Key;
        }
        if (page.Objects.Length > pageSize || page.Continuation is not null &&
            (page.Continuation.Length is 0 or > 2048 || page.Continuation == cursor?.Continuation))
            throw new InvalidDataException("Storage inventory returned an invalid page.");
        var report = await ReviewAsync(day, new PrivateInventoryPage(scope, page.Objects, page.Ignored, false),
            record, actor, now, ct);
        var next = page.Continuation is null ? null : new StorageInspectionCursor(actor, day, scope, pageSize,
            record, page.Continuation, last, (cursor?.ExpiresUnix ?? now.AddDays(7).ToUnixTimeSeconds())).Protect(protection);
        return new(report, next);
    }

    public async Task<StorageQuarantineHistory?> HistoryAsync(string objectId, int offset, int limit, CancellationToken ct)
    {
        var observation = await db.StorageOrphanObservations.AsNoTracking().SingleOrDefaultAsync(x => x.ObjectId == objectId, ct);
        if (observation is null) return null;
        var rows = await db.StorageOrphanEvents.AsNoTracking().Where(x => x.ObjectId == objectId)
            .OrderBy(x => x.OccurredUnix).ThenBy(x => x.Id).Skip(offset).Take(limit).ToArrayAsync(ct);
        return new(objectId, observation.Scope, DateOnly.FromDayNumber(observation.DayNumber), observation.Version,
            Utc(observation.FirstObservedUnix), observation.Protected,
            rows.Select(x => new StorageQuarantineEvent(x.Id, x.ActorId, Utc(x.OccurredUnix), x.Version,
                Utc(x.FirstObservedUnix), x.Protected, x.PreviousVersion,
                x.PreviousFirstObservedUnix is { } previous ? Utc(previous) : null, x.PreviouslyProtected)).ToArray());
    }

    private static DateTimeOffset Utc(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix);

    private static void ValidateDay(DateOnly day, DateTimeOffset now)
    {
        if (day > DateOnly.FromDateTime(now.UtcDateTime)) throw new ArgumentException("The inventory date is in the future.");
    }

    private async Task<StorageInspectionReport> ReviewAsync(DateOnly day, PrivateInventoryPage page, bool record,
        Guid actor, DateTimeOffset now, CancellationToken ct)
    {
        var dayPrefix = StorageInventoryRules.Prefix(day) + "/";
        if (page.Objects.Any(item => !item.Key.StartsWith(dayPrefix, StringComparison.Ordinal) ||
                !StorageInventoryRules.ManagedFileName().IsMatch(item.Key[dayPrefix.Length..])) ||
            page.Objects.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != page.Objects.Length)
            throw new InvalidDataException("Invalid private inventory key.");
        var paths = page.Objects.Select(x => x.Key.ToUpperInvariant()).Distinct().ToArray();
        var references = await ReadReferencesAsync(paths, ct);
        var ids = page.Objects.Select(item => StorageInventoryRules.Hash(page.Scope + "\n" + item.Key)).ToArray();
        var existing = await db.StorageOrphanObservations.Where(x => x.Scope == page.Scope && x.DayNumber == day.DayNumber && ids.Contains(x.ObjectId))
            .ToDictionaryAsync(x => x.ObjectId, ct);
        var age = Math.Clamp(configuration.GetValue("Storage:OrphanMinimumAgeHours", 72), 24, 8760);
        var quarantine = Math.Clamp(configuration.GetValue("Storage:OrphanQuarantineDays", 7), 1, 365);
        var persist = record && !page.Truncated;
        var items = new List<StorageInspectionItem>();
        for (var index = 0; index < page.Objects.Length; index++)
        {
            var item = page.Objects[index];
            var objectId = ids[index];
            var linked = references.Contains(item.Key);
            var recent = item.ModifiedAt > now.AddHours(-age);
            var version = StorageInventoryRules.Hash(item.Version);
            existing.TryGetValue(objectId, out var prior);
            if (persist)
            {
                if (!linked && !recent && prior is null)
                {
                    prior = new StorageOrphanObservation { ObjectId = objectId, Scope = page.Scope,
                        DayNumber = day.DayNumber, Version = version, FirstObservedUnix = now.ToUnixTimeSeconds() };
                    db.StorageOrphanObservations.Add(prior);
                    RecordTransition(objectId, actor, now, version, false, null);
                }
                else if (prior is not null && (prior.Protected != (linked || recent) || prior.Version != version))
                {
                    RecordTransition(objectId, actor, now, version, linked || recent, prior);
                    prior.Protected = linked || recent;
                    prior.Version = version;
                    prior.FirstObservedUnix = now.ToUnixTimeSeconds();
                    prior.Revision = Guid.NewGuid();
                }
            }
            var first = !linked && !recent && prior is not null && prior.Version == version && !prior.Protected
                ? DateTimeOffset.FromUnixTimeSeconds(prior.FirstObservedUnix) : (DateTimeOffset?)null;
            var due = first?.AddDays(quarantine);
            var status = linked ? "referenced" : recent ? "protected_recent" : page.Truncated ? "incomplete_inventory" :
                first is null ? "candidate" : due <= now ? "review_eligible" : "quarantined";
            items.Add(new(objectId, item.ModifiedAt, status, first, due));
        }
        if (persist)
        {
            AddAudit(actor, day, "observed", 200, now);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                await RecordFailureAsync(actor, day, "retry_conflict", 409, ct);
                throw new InvalidOperationException("The storage review changed. Retry the inspection.");
            }
        }
        return new(day, page.Scope, page.Truncated, page.Ignored, persist, false,
            items.OrderBy(x => x.ObjectId, StringComparer.Ordinal).ToArray());
    }

    private void RecordTransition(string objectId, Guid actor, DateTimeOffset now, string version,
        bool isProtected, StorageOrphanObservation? previous) =>
        db.StorageOrphanEvents.Add(new StorageOrphanEvent
        {
            ObjectId = objectId, ActorId = actor, OccurredUnix = now.ToUnixTimeSeconds(), Version = version,
            FirstObservedUnix = now.ToUnixTimeSeconds(), Protected = isProtected, PreviousVersion = previous?.Version,
            PreviousFirstObservedUnix = previous?.FirstObservedUnix, PreviouslyProtected = previous?.Protected
        });

    private async Task<HashSet<string>> ReadReferencesAsync(string[] keys, CancellationToken ct)
    {
        var documents = db.ProjectDocuments.AsNoTracking().Select(x => x.StoragePath);
        var audio = db.VoiceTranscripts.AsNoTracking().Select(x => x.AudioStoragePath);
        var exports = db.ExportRecords.AsNoTracking().Where(x => x.StoragePath != null).Select(x => x.StoragePath!);
        var avatars = db.Users.AsNoTracking().Where(x => x.ProfileImageStoragePath != null).Select(x => x.ProfileImageStoragePath!);
        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in new[] { documents, audio, exports, avatars })
        {
            foreach (var batch in keys.Chunk(100))
            {
                var paths = await source.Select(path => path.Replace("\\", "/").ToUpper())
                    .Where(path => batch.Contains(path)).Distinct().ToArrayAsync(ct);
                results.UnionWith(paths);
            }
        }
        return results;
    }

    public async Task RecordFailureAsync(Guid actor, DateOnly day, string code, int status, CancellationToken ct)
    {
        AddAudit(actor, day, code, status, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
    }

    private void AddAudit(Guid actor, DateOnly day, string action, int status, DateTimeOffset now) =>
        db.AuditEvents.Add(new AuditEvent { UserId = actor, Method = "POST",
            Path = AuditPath + action + "/" + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            StatusCode = status, OccurredAt = now });
}
