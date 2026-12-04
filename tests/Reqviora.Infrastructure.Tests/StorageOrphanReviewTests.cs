using System.Net;
using Microsoft.AspNetCore.DataProtection;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class StorageOrphanReviewTests
{
    private static readonly DateOnly Day = new(2026, 10, 1);
    private const string Prefix = "2026/10/01/";

    [Theory]
    [MemberData(nameof(PersistenceDatabase.Providers), MemberType = typeof(PersistenceDatabase))]
    public async Task Dry_run_and_quarantine_preserve_objects_and_recheck_references(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider);
        await using var db = database.Open();
        var key = Prefix + new string('a', 32) + ".pdf";
        var avatar = Prefix + new string('b', 32) + ".png";
        var voiceKey = Prefix + new string('c', 32) + ".wav";
        var clock = new ReviewClock(new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero));
        var owner = new User { Email = "inventory@example.test", NormalizedEmail = "INVENTORY@EXAMPLE.TEST",
            ProfileImageStoragePath = avatar.ToUpperInvariant().Replace('/', '\\') };
        var project = new Project { OwnerId = owner.Id, Name = "Inventory fixture", PrimaryPlatform = "web" };
        db.AddRange(owner, project, new VoiceTranscript { ProjectId = project.Id,
            AudioFileId = Guid.NewGuid(), AudioStoragePath = voiceKey });
        await db.SaveChangesAsync();
        var fixedInventory = new TestInventory([
            new(key, clock.Now.AddDays(-8), "unchanged"),
            new(avatar, clock.Now.AddDays(-8), "profile"),
            new(voiceKey, clock.Now.AddDays(-8), "audio"),
            new(Prefix + new string('d', 32), clock.Now.AddHours(-1), "recent")
        ]);
        var review = new StorageOrphanReview(db, fixedInventory, new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Storage:OrphanQuarantineDays"] = "1" }).Build(), clock,
            new EphemeralDataProtectionProvider());
        var dry = await review.InspectAsync(Day, false, owner.Id, default);
        Assert.Equal(2, dry.Objects.Count(x => x.State == "referenced"));
        Assert.Single(dry.Objects, x => x.State == "protected_recent");
        var candidate = Assert.Single(dry.Objects, x => x.State == "candidate");
        Assert.Empty(await db.StorageOrphanObservations.ToArrayAsync());
        Assert.False(dry.DeletionEnabled);
        fixedInventory.Truncated = true;
        var incomplete = await review.InspectAsync(Day, true, owner.Id, default);
        Assert.False(incomplete.QuarantineRecorded);
        Assert.Single(incomplete.Objects, x => x.State == "incomplete_inventory");
        fixedInventory.Truncated = false;
        await review.InspectAsync(Day, true, owner.Id, default);
        await review.InspectAsync(Day, true, owner.Id, default);
        Assert.Single(await db.StorageOrphanObservations.ToArrayAsync());
        Assert.Single(await db.StorageOrphanEvents.ToArrayAsync());
        clock.Now = clock.Now.AddDays(2);
        var eligible = await review.InspectAsync(Day, false, owner.Id, default);
        Assert.Equal("review_eligible", eligible.Objects.Single(x => x.ObjectId == candidate.ObjectId).State);

        db.ProjectDocuments.Add(new ProjectDocument { ProjectId = project.Id, StoragePath = key,
            FileName = "claimed.pdf", MediaType = "application/pdf" });
        await db.SaveChangesAsync();
        var protectedAfter = await review.InspectAsync(Day, true, owner.Id, default);
        Assert.Equal("referenced", protectedAfter.Objects.Single(x => x.ObjectId == candidate.ObjectId).State);
        Assert.True((await db.StorageOrphanObservations.AsNoTracking().SingleAsync()).Protected);
        var history = (await review.HistoryAsync(candidate.ObjectId, 0, 10, default))!;
        Assert.Collection(history.Events,
            initial => Assert.Null(initial.PreviousVersion),
            linked =>
            {
                Assert.True(linked.Protected);
                Assert.False(linked.PreviouslyProtected);
                Assert.Equal(history.Events[0].FirstObservedAt, linked.PreviousFirstObservedAt);
            });
    }

    [Theory]
    [MemberData(nameof(PersistenceDatabase.Providers), MemberType = typeof(PersistenceDatabase))]
    public async Task Paginated_recording_is_resumable_bound_to_the_request_and_idempotent(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider);
        var clock = new ReviewClock(new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero));
        var crypto = new EphemeralDataProtectionProvider();
        var actor = Guid.NewGuid();
        var source = new TestInventory(Enumerable.Range(1, 6).Select(x =>
            new InventoryObject(Prefix + $"{x:x32}.pdf", clock.Now.AddDays(-8), "v1")).ToArray());
        await using var firstDb = database.Open();
        var scanner = new StorageOrphanReview(firstDb, source, new ConfigurationBuilder().Build(), clock, crypto);
        var first = await scanner.InspectPageAsync(Day, true, 4, null, actor, default);
        Assert.NotNull(first.NextCursor);
        Assert.True(first.Inspection.QuarantineRecorded);
        await Assert.ThrowsAsync<ArgumentException>(() => scanner.InspectPageAsync(Day.AddDays(-1), true, 4, first.NextCursor, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => scanner.InspectPageAsync(Day, true, 4, first.NextCursor, Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => scanner.InspectPageAsync(Day, false, 4, first.NextCursor, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => scanner.InspectPageAsync(Day, true, 3, first.NextCursor, actor, default));
        await Assert.ThrowsAsync<ArgumentException>(() => scanner.InspectPageAsync(Day, true, 4, "tampered", actor, default));
        var changedBucket = new StorageOrphanReview(firstDb, new TestInventory([], new string('2', 64)),
            new ConfigurationBuilder().Build(), clock, crypto);
        await Assert.ThrowsAsync<ArgumentException>(() => changedBucket.InspectPageAsync(Day, true, 4, first.NextCursor, actor, default));

        await using var nextDb = database.Open();
        var resumed = new StorageOrphanReview(nextDb, source, new ConfigurationBuilder().Build(), clock, crypto);
        var next = await resumed.InspectPageAsync(Day, true, 4, first.NextCursor, actor, default);
        Assert.Null(next.NextCursor);
        Assert.Equal(6, first.Inspection.Objects.Concat(next.Inspection.Objects).Select(x => x.ObjectId).Distinct().Count());
        await resumed.InspectPageAsync(Day, true, 4, first.NextCursor, actor, default);
        Assert.Equal(6, await nextDb.StorageOrphanObservations.CountAsync());
        Assert.Equal(6, await nextDb.StorageOrphanEvents.CountAsync());
        clock.Now = clock.Now.AddDays(8);
        await Assert.ThrowsAsync<ArgumentException>(() => resumed.InspectPageAsync(Day, true, 4, first.NextCursor, actor, default));
    }

    [NativeRegistrationDatabaseFact]
    public async Task Concurrent_native_pages_never_duplicate_observations_or_history()
    {
        foreach (var provider in PersistenceDatabase.Providers().Select(x => (string)x[0]).Where(x => x != "sqlite"))
        {
            await using var database = await PersistenceDatabase.CreateAsync(provider);
            var clock = new ReviewClock(new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero));
            var source = new TestInventory([new(Prefix + new string('a', 32), clock.Now.AddDays(-7), "fixture")]);
            var protection = new EphemeralDataProtectionProvider();
            var config = new ConfigurationBuilder().Build();
            var actor = Guid.NewGuid();
            await using var first = database.Open();
            await using var second = database.Open();
            async Task<bool> ObserveAsync(Reqviora.Infrastructure.Persistence.ReqvioraDbContext db)
            {
                try
                {
                    await new StorageOrphanReview(db, source, config, clock, protection)
                        .InspectPageAsync(Day, true, 10, null, actor, default);
                    return true;
                }
                catch (InvalidOperationException error) when (error.Message.Contains("Retry the inspection", StringComparison.Ordinal))
                {
                    return false;
                }
            }
            var outcomes = await Task.WhenAll(ObserveAsync(first), ObserveAsync(second));
            Assert.Contains(true, outcomes);
            await using var check = database.Open();
            Assert.Equal(1, await check.StorageOrphanObservations.CountAsync());
            Assert.Equal(1, await check.StorageOrphanEvents.CountAsync());
        }
    }

    [NativeRegistrationDatabaseFact]
    public async Task Native_upgrade_preserves_existing_quarantine_before_the_first_new_event()
    {
        foreach (var provider in PersistenceDatabase.Providers().Select(x => (string)x[0]).Where(x => x != "sqlite"))
        {
            await using var database = await PersistenceDatabase.CreateAsync(provider, "RecordStorageQuarantineObservations");
            await using var db = database.Open();
            var clock = new ReviewClock(new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero));
            var key = Prefix + new string('a', 32);
            var inventory = new TestInventory([new(key, clock.Now.AddDays(-7), "updated")]);
            var objectId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(inventory.InventoryScope + "\n" + key)));
            var first = clock.Now.AddDays(-3);
            var previous = new StorageOrphanObservation
            {
                ObjectId = objectId, Scope = inventory.InventoryScope, DayNumber = Day.DayNumber,
                Version = new string('B', 64), FirstObservedUnix = first.ToUnixTimeSeconds()
            };
            db.StorageOrphanObservations.Add(previous);
            await db.SaveChangesAsync();
            await db.Database.MigrateAsync();
            db.ChangeTracker.Clear();
            var scanner = new StorageOrphanReview(db, inventory, new ConfigurationBuilder().Build(), clock,
                new EphemeralDataProtectionProvider());
            var before = (await scanner.HistoryAsync(objectId, 0, 10, default))!;
            Assert.Equal(first, before.FirstObservedAt);
            Assert.Empty(before.Events);
            await scanner.InspectPageAsync(Day, true, 10, null, Guid.NewGuid(), default);
            var after = (await scanner.HistoryAsync(objectId, 0, 10, default))!;
            var transition = Assert.Single(after.Events);
            Assert.Equal(previous.Version, transition.PreviousVersion);
            Assert.Equal(first, transition.PreviousFirstObservedAt);
            Assert.Equal(clock.Now, after.FirstObservedAt);
        }
    }

    [Fact]
    public async Task Local_inventory_only_lists_managed_files_under_the_requested_day()
    {
        var temp = Directory.CreateTempSubdirectory("reqviora-inventory-test-");
        try
        {
            var day = Directory.CreateDirectory(Path.Combine(temp.FullName, "2026", "10", "01"));
            var name = new string('e', 32) + ".pdf";
            await File.WriteAllTextAsync(Path.Combine(day.FullName, name), "fixture");
            await File.WriteAllTextAsync(Path.Combine(day.FullName, "unmanaged.txt"), "keep");
            await File.WriteAllTextAsync(Path.Combine(temp.FullName, new string('f', 32)), "outside day");
            var storage = new FileStorageService(Options.Create(new StorageOptions { RootPath = temp.FullName }),
                new UnusedScanner(), NullLogger<FileStorageService>.Instance);
            var result = await storage.ListAsync(Day, default);
            Assert.Equal(Prefix + name, Assert.Single(result.Objects).Key);
            Assert.Equal(1, result.Ignored);
            Assert.Equal(3, Directory.GetFiles(temp.FullName, "*", SearchOption.AllDirectories).Length);
        }
        finally { temp.Delete(recursive: true); }
    }

    [Fact]
    public async Task Supabase_inventory_uses_the_private_bucket_and_ignores_unmanaged_provider_keys()
    {
        using var client = new HttpClient(new ListingHandler()) { BaseAddress = new Uri("https://storage.example.test/") };
        var storage = new SupabaseFileStorageService(client,
            Options.Create(new StorageOptions { SupabaseBucket = "fixture-private", SupabaseServiceKey = "fixture" }),
            new UnusedScanner());
        var result = await storage.ListAsync(Day, default);
        Assert.Equal(Prefix + new string('e', 32) + ".zip", Assert.Single(result.Objects).Key);
        Assert.Equal(1, result.Ignored);
    }

    [Fact]
    public async Task Local_keyset_pages_resume_beyond_the_old_day_limit()
    {
        var temp = Directory.CreateTempSubdirectory("reqviora-inventory-pages-");
        try
        {
            var day = Directory.CreateDirectory(Path.Combine(temp.FullName, "2026", "10", "01"));
            for (var i = 601; i > 0; i--)
                await File.WriteAllTextAsync(Path.Combine(day.FullName, $"{i:x32}.pdf"), "fixture");
            var storage = new FileStorageService(Options.Create(new StorageOptions { RootPath = temp.FullName }),
                new UnusedScanner(), NullLogger<FileStorageService>.Instance);
            string? cursor = null;
            var keys = new List<string>();
            do
            {
                var page = await storage.ListPageAsync(Day, 120, cursor, default);
                Assert.InRange(page.Objects.Length, 1, 120);
                keys.AddRange(page.Objects.Select(x => x.Key));
                cursor = page.Continuation;
            } while (cursor is not null);
            Assert.Equal(Enumerable.Range(1, 601).Select(i => Prefix + $"{i:x32}.pdf"), keys);
        }
        finally { temp.Delete(recursive: true); }
    }

    [Fact]
    public async Task Supabase_resumes_using_the_opaque_list_v2_cursor()
    {
        using var client = new HttpClient(new PaginatedListingHandler()) { BaseAddress = new Uri("https://storage.example.test/") };
        var storage = new SupabaseFileStorageService(client,
            Options.Create(new StorageOptions { SupabaseBucket = "fixture-private", SupabaseServiceKey = "fixture" }),
            new UnusedScanner());
        string? cursor = null;
        var keys = new List<string>();
        do
        {
            var page = await storage.ListPageAsync(Day, 100, cursor, default);
            keys.AddRange(page.Objects.Select(x => x.Key));
            cursor = page.Continuation;
        } while (cursor is not null);
        Assert.Equal(Enumerable.Range(1, 501).Select(i => Prefix + $"{i:x32}.pdf"), keys);
    }

    private sealed class TestInventory(InventoryObject[] objects, string? scope = null) : IPrivateObjectInventory
    {
        public string InventoryScope => scope ?? new string('1', 64);
        public bool Truncated { get; set; }
        public Task<PrivateInventoryPage> ListAsync(DateOnly day, CancellationToken ct) =>
            Task.FromResult(new PrivateInventoryPage(InventoryScope, objects, 0, Truncated));
        public Task<PrivateInventoryBatch> ListPageAsync(DateOnly day, int limit, string? continuation, CancellationToken ct)
        {
            var ordered = objects.OrderBy(x => x.Key, StringComparer.Ordinal).Where(x =>
                StringComparer.Ordinal.Compare(x.Key, continuation) > 0).Take(limit + 1).ToArray();
            return Task.FromResult(new PrivateInventoryBatch(ordered.Take(limit).ToArray(), 0,
                ordered.Length > limit ? ordered[limit - 1].Key : null));
        }
    }

    private sealed class ReviewClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class UnusedScanner : IFileThreatScanner
    {
        public Task<FileThreatScanResult> ScanAsync(Stream content, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Inventory should not open file contents.");
    }

    private sealed class ListingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/storage/v1/object/list/fixture-private", request.RequestUri!.AbsolutePath);
            var requestJson = await request.Content!.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
            Assert.Equal("2026/10/01", requestJson.GetProperty("prefix").GetString());
            var updated = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new[]
                {
                    new { name = new string('e', 32) + ".zip", id = Guid.NewGuid(), updated_at = updated },
                    new { name = "../unmanaged", id = Guid.NewGuid(), updated_at = updated }
                })
            };
        }
    }

    private sealed class PaginatedListingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/storage/v1/object/list-v2/fixture-private", request.RequestUri!.AbsolutePath);
            var payload = await request.Content!.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
            Assert.Equal(Prefix, payload.GetProperty("prefix").GetString());
            Assert.Equal(100, payload.GetProperty("limit").GetInt32());
            Assert.False(payload.GetProperty("with_delimiter").GetBoolean());
            var after = payload.TryGetProperty("cursor", out var cursor)
                ? int.Parse(cursor.GetString()!.AsSpan("opaque:".Length), System.Globalization.CultureInfo.InvariantCulture)
                : 0;
            var take = Math.Min(100, 501 - after);
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    hasNext = after + take < 501,
                    nextCursor = after + take < 501 ? $"opaque:{after + take}" : null,
                    folders = Array.Empty<object>(),
                    objects = Enumerable.Range(after + 1, take).Select(i => new
                    {
                        name = Prefix + $"{i:x32}.pdf",
                        id = Guid.NewGuid(),
                        updated_at = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero)
                    })
                })
            };
        }
    }
}
