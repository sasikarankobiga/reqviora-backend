
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class ProjectDraftService
{
    private readonly ReqvioraDbContext _dbContext;

    public ProjectDraftService(ReqvioraDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // TASK 9 - Save draft and create revision history.
    public async Task<ProjectDraft> SaveAsync(
        Guid projectId,
        string draftJson,
        Guid? expectedToken,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException(
                "Project ID is required.",
                nameof(projectId));
        }

        if (string.IsNullOrWhiteSpace(draftJson))
        {
            throw new ArgumentException(
                "Draft JSON is required.",
                nameof(draftJson));
        }

        // Validate JSON before saving.
        try
        {
            using var document = JsonDocument.Parse(draftJson);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException(
                "Draft must contain valid JSON.",
                nameof(draftJson),
                ex);
        }

        var now = DateTime.UtcNow;

        // Find existing draft.
        var draft = await _dbContext.ProjectDrafts
            .SingleOrDefaultAsync(
                d => d.ProjectId == projectId,
                cancellationToken);

        if (draft is null)
        {
            if (expectedToken.HasValue)
            {
                throw new InvalidOperationException(
                    "The draft no longer exists.");
            }

            // Create first draft.
            draft = new ProjectDraft
            {
                ProjectId = projectId,
                DraftJson = draftJson,
                Version = 1,
                ConcurrencyToken = Guid.NewGuid(),
                UpdatedAtUtc = now
            };

            _dbContext.ProjectDrafts.Add(draft);
        }
        else
        {
            // Check concurrent changes.
            if (!expectedToken.HasValue ||
                draft.ConcurrencyToken != expectedToken.Value)
            {
                throw new DbUpdateConcurrencyException(
                    "The draft was changed by another user.");
            }

            // Update current draft.
            draft.DraftJson = draftJson;
            draft.Version++;
            draft.ConcurrencyToken = Guid.NewGuid();
            draft.UpdatedAtUtc = now;
        }

        // Find most recent historical revision.
        var previousRevision = await _dbContext
            .DesignDraftVersions
            .AsNoTracking()
            .Where(v => v.ProjectDraftId == draft.Id)
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(cancellationToken);

        // Create new revision snapshot.
        var revision = new DesignDraftVersion
        {
            ProjectDraftId = draft.Id,
            ProjectId = projectId,
            Version = draft.Version,
            DraftJson = draft.DraftJson,
            BlueprintJson = null,
            BasedOnRevisionId = previousRevision?.Id,
            SavedAt = now
        };

        _dbContext.DesignDraftVersions.Add(revision);

        // Save draft and revision together.
        await _dbContext.SaveChangesAsync(cancellationToken);

        return draft;
    }

    // TASK 3 - Resume latest draft.
    public async Task<ProjectDraft?> ResumeAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException(
                "Project ID is required.",
                nameof(projectId));
        }

        return await _dbContext.ProjectDrafts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                d => d.ProjectId == projectId,
                cancellationToken);
    }

    // TASK 9 - Get all revision history.
    public async Task<List<DesignDraftVersion>> GetHistoryAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException(
                "Project ID is required.",
                nameof(projectId));
        }

        return await _dbContext.DesignDraftVersions
            .AsNoTracking()
            .Where(v => v.ProjectId == projectId)
            .OrderByDescending(v => v.Version)
            .ToListAsync(cancellationToken);
    }

    // TASK 9 - Get a specific revision.
    public async Task<DesignDraftVersion?> GetRevisionAsync(
        Guid projectId,
        int version,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException(
                "Project ID is required.",
                nameof(projectId));
        }

        if (version < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(version),
                "Version must be greater than zero.");
        }

        return await _dbContext.DesignDraftVersions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                v => v.ProjectId == projectId &&
                     v.Version == version,
                cancellationToken);
    }
}
