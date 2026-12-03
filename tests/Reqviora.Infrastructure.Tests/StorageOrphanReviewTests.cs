using System.Net;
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
            new Dictionary<string, string?> { ["Storage:OrphanQuarantineDays"] = "1" }).Build(), clock);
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
        clock.Now = clock.Now.AddDays(2);
        var eligible = await review.InspectAsync(Day, false, owner.Id, default);
        Assert.Equal("review_eligible", eligible.Objects.Single(x => x.ObjectId == candidate.ObjectId).State);

        db.ProjectDocuments.Add(new ProjectDocument { ProjectId = project.Id, StoragePath = key,
            FileName = "claimed.pdf", MediaType = "application/pdf" });
        await db.SaveChangesAsync();
        var protectedAfter = await review.InspectAsync(Day, true, owner.Id, default);
        Assert.Equal("referenced", protectedAfter.Objects.Single(x => x.ObjectId == candidate.ObjectId).State);
        Assert.True((await db.StorageOrphanObservations.AsNoTracking().SingleAsync()).Protected);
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

    private sealed class TestInventory(InventoryObject[] objects) : IPrivateObjectInventory
    {
        public bool Truncated { get; set; }
        public Task<PrivateInventoryPage> ListAsync(DateOnly day, CancellationToken ct) =>
            Task.FromResult(new PrivateInventoryPage(new string('1', 64), objects, 0, Truncated));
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
}
