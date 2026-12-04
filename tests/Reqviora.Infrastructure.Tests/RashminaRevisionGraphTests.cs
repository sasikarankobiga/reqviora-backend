using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;

namespace Reqviora.Infrastructure.Tests;

public sealed class RashminaRevisionGraphTests
{
    public static IEnumerable<object[]> Providers() => PersistenceDatabase.Providers();

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Traceability_and_navigation_links_are_unique_and_revision_scoped(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider);
        await using var db = database.Open();
        var email = $"{Guid.NewGuid():N}@example.invalid";
        var owner = new User
        {
            Email = email, NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "Graph fixture", PasswordHash = "fixture"
        };
        var project = new Project { OwnerId = owner.Id, Name = "Revision graph fixture" };
        db.AddRange(owner, project);
        await db.SaveChangesAsync();

        var draft = new ProjectDraft { ProjectId = project.Id, Version = 2 };
        db.ProjectDrafts.Add(draft);
        await db.SaveChangesAsync();
        var first = new DesignDraftVersion
        {
            ProjectDraftId = draft.Id, ProjectId = project.Id, Version = 1,
            SavedAt = DateTimeOffset.UtcNow
        };
        var second = new DesignDraftVersion
        {
            ProjectDraftId = draft.Id, ProjectId = project.Id, Version = 2,
            SavedAt = DateTimeOffset.UtcNow
        };
        db.DesignDraftVersions.AddRange(first, second);
        await db.SaveChangesAsync();

        db.AddRange(
            new DraftRequirement(first.Id, "REQ-1", "First requirement", "manual", "confirmed"),
            new DraftFeature(first.Id, "FEAT-1", "First feature"),
            new DraftScreen(first.Id, "SCR-1", "First screen"),
            new DraftScreen(first.Id, "SCR-2", "Second screen"),
            new DraftRequirement(second.Id, "REQ-2", "Other revision requirement", "manual", "confirmed"),
            new DraftFeature(second.Id, "FEAT-2", "Other revision feature"),
            new DraftScreen(second.Id, "SCR-3", "Other revision screen"));
        await db.SaveChangesAsync();
        db.ScreenActions.Add(new ScreenAction(first.Id, "ACT-1", "SCR-1", "CMP-1", "navigate"));
        await db.SaveChangesAsync();

        db.AddRange(
            new DraftFeatureRequirement(first.Id, "FEAT-1", "REQ-1"),
            new DraftScreenFeature(first.Id, "SCR-1", "FEAT-1"),
            new NavigationEdge(first.Id, "EDGE-1", "SCR-1", "SCR-2", "ACT-1"));
        await db.SaveChangesAsync();

        // Exercise relational constraints rather than EF's tracked-key checks.
        foreach (var invalid in new object[]
        {
            new DraftFeatureRequirement(first.Id, "FEAT-1", "REQ-1"),
            new DraftFeatureRequirement(first.Id, "FEAT-1", "REQ-2"),
            new DraftScreenFeature(first.Id, "SCR-1", "FEAT-1"),
            new DraftScreenFeature(first.Id, "SCR-1", "FEAT-2"),
            new NavigationEdge(first.Id, "EDGE-1", "SCR-1", "SCR-2", "ACT-1"),
            new NavigationEdge(first.Id, "EDGE-2", "SCR-1", "SCR-3", "ACT-1"),
            new NavigationEdge(first.Id, "EDGE-3", "SCR-2", "SCR-1", "ACT-1")
        })
        {
            db.ChangeTracker.Clear();
            db.Add(invalid);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        db.ChangeTracker.Clear();
        Assert.Single(await db.DraftFeatureRequirements.ToListAsync());
        Assert.Single(await db.DraftScreenFeatures.ToListAsync());
        Assert.Single(await db.NavigationEdges.ToListAsync());
    }
}
