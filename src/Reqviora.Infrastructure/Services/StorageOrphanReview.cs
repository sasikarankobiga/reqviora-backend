using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed record StorageInspectionItem(string ObjectId, DateTimeOffset ModifiedAt, string State,
    DateTimeOffset? FirstObservedAt, DateTimeOffset? ReviewDueAt);
public sealed record StorageInspectionReport(DateOnly Day, string Scope, bool Truncated, int Ignored,
    bool QuarantineRecorded, bool DeletionEnabled, StorageInspectionItem[] Objects);

public sealed class StorageOrphanReview(ReqvioraDbContext db, IPrivateObjectInventory inventory,
    IConfiguration configuration, TimeProvider clock)
{
    private const string AuditPath = "/internal/storage/orphan/";

    public async Task<StorageInspectionReport> InspectAsync(DateOnly day, bool record, Guid actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (day > DateOnly.FromDateTime(now.UtcDateTime)) throw new ArgumentException("The inventory date is in the future.");
        var page = await inventory.ListAsync(day, ct);
        var dayPrefix = StorageInventoryRules.Prefix(day) + "/";
        if (page.Objects.Any(item => !item.Key.StartsWith(dayPrefix, StringComparison.Ordinal) ||
                !StorageInventoryRules.ManagedFileName().IsMatch(item.Key[dayPrefix.Length..])))
            throw new InvalidDataException("Invalid private inventory key.");
        var paths = page.Objects.Select(x => x.Key.ToUpperInvariant()).Distinct().ToArray();
        var references = await ReadReferencesAsync(paths, ct);
        var existing = await db.StorageOrphanObservations.Where(x => x.Scope == page.Scope && x.DayNumber == day.DayNumber)
            .ToDictionaryAsync(x => x.ObjectId, ct);
        var age = Math.Clamp(configuration.GetValue("Storage:OrphanMinimumAgeHours", 72), 24, 8760);
        var quarantine = Math.Clamp(configuration.GetValue("Storage:OrphanQuarantineDays", 7), 1, 365);
        var persist = record && !page.Truncated;
        var items = new List<StorageInspectionItem>();
        foreach (var item in page.Objects)
        {
            var objectId = StorageInventoryRules.Hash(page.Scope + "\n" + item.Key);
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
                }
                else if (prior is not null && (prior.Protected != (linked || recent) || prior.Version != version))
                {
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
