 rashmina-integration
using System.Data;
using System.Diagnostics;
 develop
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Reqviora.Application.Features.SecondBrain;
using Reqviora.Application.Features.RequirementReview;
using Reqviora.Application.Features.UIGeneration.Blueprint.Validation;
using Reqviora.Application.Features.UIGeneration.Blueprint.Models;
using Reqviora.Application.Features.GuidedBuilder;
using Reqviora.Application.Features.Validation;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Authorization;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class ProjectDraftService(ReqvioraDbContext db, IRequirementReviewStore reviews,
    IValidationHealth? health = null)
{
    public Task<ProjectDraft> SaveAsync(
        Guid projectId, Guid actorId, string draftJson, Guid? expectedToken, CancellationToken cancellationToken = default) =>
        SaveCoreAsync(projectId, actorId, draftJson, null, expectedToken, cancellationToken);

    public Task<ProjectDraft> SaveDesignAsync(
        Guid projectId, Guid actorId, string draftJson, BlueprintDocument blueprint, Guid? expectedToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        if (blueprint.ProjectId != projectId)
            throw new ArgumentException("The Blueprint must belong to the project.", nameof(blueprint));

        return SaveCoreAsync(projectId, actorId, draftJson, blueprint, expectedToken, cancellationToken);
    }

    public async Task<ProjectDraft?> ResumeAsync(Guid projectId, Guid actorId, CancellationToken cancellationToken = default)
    {
        await ProjectOwnerAccess.RequireReadAsync(db, projectId, actorId, cancellationToken);
        return await db.ProjectDrafts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ProjectId == projectId, cancellationToken);
    }

    public async Task<IReadOnlyList<DesignDraftVersion>> GetDraftHistoryAsync(
        Guid projectId, Guid actorId, CancellationToken cancellationToken = default)
    {
        await ProjectOwnerAccess.RequireReadAsync(db, projectId, actorId, cancellationToken);
        return await db.DesignDraftVersions.AsNoTracking().Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.Version).ToArrayAsync(cancellationToken);
    }

 rashmina-integration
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

    public async Task<IReadOnlyList<ApprovedRevision>> GetRevisionHistoryAsync(
        Guid projectId, Guid actorId, CancellationToken cancellationToken = default)
    {
        await ProjectOwnerAccess.RequireReadAsync(db, projectId, actorId, cancellationToken);
        return await db.ApprovedRevisions.AsNoTracking().Where(x => x.ProjectId == projectId)
            .Join(db.DesignDraftVersions, revision => revision.DraftVersionId, version => version.Id,
                (revision, version) => new { Revision = revision, version.Version })
            .OrderByDescending(x => x.Version).Select(x => x.Revision).ToArrayAsync(cancellationToken);
    }

    public async Task<ProjectDraft> RestoreVersionAsync(
        Guid projectId, Guid actorId, int versionNumber, Guid expectedToken,
        CancellationToken cancellationToken = default)
    {
        if (versionNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(versionNumber));
        await ProjectOwnerAccess.RequireWriteAsync(db, projectId, actorId, cancellationToken);
        return await WithProjectReviewLockAsync(projectId, async () =>
        {
            var draft = await GetRequiredDraftAsync(projectId, expectedToken, cancellationToken);
            EnsureOpen(draft);
            if (draft.Version == versionNumber)
                throw new InvalidOperationException("The requested version is already current.");
            var historical = await db.DesignDraftVersions.AsNoTracking().SingleOrDefaultAsync(
                item => item.ProjectDraftId == draft.Id && item.ProjectId == projectId &&
                    item.Version == versionNumber, cancellationToken)
                ?? throw new KeyNotFoundException("The requested draft version was not found.");
            BlueprintDocument? blueprint = null;
            if (historical.BlueprintJson is not null)
            {
                blueprint = JsonSerializer.Deserialize<BlueprintDocument>(historical.BlueprintJson, DraftBlueprint.Json)
                    ?? throw new InvalidDataException("The historical Blueprint is unavailable.");
                await RequireConfirmationsAsync(projectId, blueprint, cancellationToken);
            }
            draft.DraftJson = historical.DraftJson;
            draft.Version = checked(draft.Version + 1);
            RotateToken(draft);
            AddDraftVersion(draft, blueprint, historical.BlueprintJson);
            await PersistDraftAsync(cancellationToken);
            return draft;
        }, cancellationToken);
    }

    public async Task<ValidationRun> ValidateAsync(
        Guid projectId, Guid actorId, Guid expectedToken, CancellationToken cancellationToken = default)
    {
        await ProjectOwnerAccess.RequireWriteAsync(db, projectId, actorId, cancellationToken);
        var draft = await GetRequiredDraftAsync(projectId, expectedToken, cancellationToken);
        EnsureOpen(draft);
        var version = await GetCurrentVersionAsync(draft, cancellationToken);
        var started = Stopwatch.GetTimestamp();
        var issues = DraftBlueprint.ValidateStored(version.BlueprintJson).ToList();
        using (var draftDocument = JsonDocument.Parse(version.DraftJson))
        {
            if (draftDocument.RootElement.TryGetProperty("guidedBuilder", out var builderElement))
            {
                var builder = builderElement.Deserialize<GuidedBuilderDocument>(DraftBlueprint.Json)
                    ?? throw new InvalidDataException("The guided builder document is unavailable.");
                issues.AddRange(GuidedBuilderValidator.Validate(builder, requireComplete: true)
                    .Select(issue => new BlueprintValidationIssue(
                        $"builder_{issue.Code}", $"guidedBuilder.{issue.Path}", issue.Message)));
            }
        }
        if (issues.Count == 0 && version.BlueprintJson is not null)
            issues.AddRange(await CheckConfirmationsAsync(projectId,
                BlueprintJsonContract.Parse(version.BlueprintJson), cancellationToken));

        var run = new ValidationRun
        {
            DraftVersionId = version.Id,
            ValidatedAt = DateTimeOffset.UtcNow,
            Passed = issues.Count == 0
        };
        run.Findings.AddRange(issues.Select((issue, ordinal) =>
            new ValidationFinding(run.Id, ordinal, issue.Code, issue.Path, issue.Message)));
        db.ValidationRuns.Add(run);
        var duration = Stopwatch.GetElapsedTime(started);
        await db.SaveChangesAsync(cancellationToken);
        if (health is not null)
            await health.RecordAsync(ValidationWorkflow.Blueprint, duration,
                issues.Select(x => new ValidationSignal(x.Code, x.Path)).ToArray(), cancellationToken);
        return run;
    }
develop

    public async Task<ApprovedRevision> ApproveAsync(
        Guid projectId, Guid actorId, Guid expectedToken, Guid validationRunId,
        CancellationToken cancellationToken = default)
    {
        var project = await ProjectOwnerAccess.RequireAsync(db, projectId, actorId, cancellationToken);
        return await WithProjectReviewLockAsync(projectId, async () =>
        {
 rashmina-integration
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

            var draft = await GetRequiredDraftAsync(projectId, expectedToken, cancellationToken);
            EnsureOpen(draft);
            var version = await GetCurrentVersionAsync(draft, cancellationToken);
            var validation = await db.ValidationRuns.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == validationRunId && x.DraftVersionId == version.Id, cancellationToken);

            if (validation is null || !validation.Passed || version.BlueprintJson is null)
                throw new InvalidOperationException("Approval requires a successful validation run for the current draft version.");

            var blueprint = JsonSerializer.Deserialize<BlueprintDocument>(version.BlueprintJson, DraftBlueprint.Json)
                ?? throw new InvalidOperationException("The validated draft has no Blueprint.");
            await RequireConfirmationsAsync(projectId, blueprint, cancellationToken);
            var approvedAt = DateTimeOffset.UtcNow;
            var revision = new ApprovedRevision
            {
                ProjectId = projectId,
                DraftVersionId = version.Id,
                ValidationRunId = validation.Id,
                ApprovedBy = actorId,
                ApprovedAt = approvedAt
 develop
            };
            revision.SnapshotJson = JsonSerializer.Serialize(new ApprovedProjectSnapshot(
                projectId, project.Name, project.Description, project.OwnerId, revision.Id,
                version.Version, version.BasedOnRevisionId, actorId, approvedAt,
                validation.Id, validation.ValidatedAt, version.DraftJson, blueprint), DraftBlueprint.Json);
            db.ApprovedRevisions.Add(revision);
            db.Approvals.Add(new Approval
            {
                ApprovedRevisionId = revision.Id,
                ProjectId = projectId,
                ReviewerId = actorId,
                Status = "Approved",
                CreatedAt = approvedAt
            });
            draft.ApprovedRevisionId = revision.Id;
            RotateToken(draft);

            // The snapshot, approval audit and concurrency-checked draft update share one EF transaction.
            await PersistDraftAsync(cancellationToken);
            return revision;
        }, cancellationToken);
    }

    public async Task<ProjectDraft> StartAfterApprovalAsync(
        Guid projectId, Guid actorId, Guid expectedToken, CancellationToken cancellationToken = default)
    {
        await ProjectOwnerAccess.RequireWriteAsync(db, projectId, actorId, cancellationToken);
        var draft = await GetRequiredDraftAsync(projectId, expectedToken, cancellationToken);
        if (draft.ApprovedRevisionId is not { } revisionId)
            throw new InvalidOperationException("The current draft is open.");

        var approved = await db.ApprovedRevisions.AsNoTracking().SingleAsync(
            x => x.Id == revisionId && x.ProjectId == projectId, cancellationToken);
        var snapshot = JsonSerializer.Deserialize<ApprovedProjectSnapshot>(approved.SnapshotJson, DraftBlueprint.Json)
            ?? throw new InvalidOperationException("The approved snapshot is unavailable.");

        var blueprintJson = JsonSerializer.Serialize(snapshot.Blueprint, DraftBlueprint.Json);
        draft.ApprovedRevisionId = null;
        draft.BasedOnRevisionId = revisionId;
        draft.DraftJson = snapshot.DraftJson;
        draft.Version = checked(draft.Version + 1);
        RotateToken(draft);
        AddDraftVersion(draft, snapshot.Blueprint, blueprintJson);
        await PersistDraftAsync(cancellationToken);
        return draft;
    }

    private async Task<ProjectDraft> SaveCoreAsync(
        Guid projectId, Guid actorId, string draftJson, BlueprintDocument? blueprint, Guid? expectedToken,
        CancellationToken cancellationToken)
    {
        await ProjectOwnerAccess.RequireWriteAsync(db, projectId, actorId, cancellationToken);
        RequireDraftJson(draftJson);
        var blueprintForVersion = blueprint;
        var blueprintJson = blueprint is null ? null : JsonSerializer.Serialize(blueprint, DraftBlueprint.Json);
        if (blueprintJson?.Length > 2_000_000)
            throw new ArgumentException("Blueprint JSON exceeds the supported size.", nameof(blueprint));

        async Task<ProjectDraft> PersistAsync()
        {
 rashmina-integration
            // Check concurrent changes.
            if (!expectedToken.HasValue ||
                draft.ConcurrencyToken != expectedToken.Value)

            if (blueprint is not null)
                await RequireConfirmationsAsync(projectId, blueprint, cancellationToken);

            var draft = await db.ProjectDrafts.SingleOrDefaultAsync(x => x.ProjectId == projectId, cancellationToken);

            if (draft is null)
            {
                if (expectedToken.HasValue)
                    throw new DbUpdateConcurrencyException("The draft no longer exists.");

                draft = new ProjectDraft { ProjectId = projectId };
                db.ProjectDrafts.Add(draft);
            }
            else
 develop
            {
                RequireToken(draft, expectedToken);
                EnsureOpen(draft);
                if (blueprint is null)
                {
                    var currentVersion = await GetCurrentVersionAsync(draft, cancellationToken);
                    // Do not retain an out-of-date Studio projection after editor changes.
                    blueprintJson = StudioProjectionChanged(currentVersion.DraftJson, draftJson)
                        ? null : currentVersion.BlueprintJson;
                    blueprintForVersion = blueprintJson is null
                        ? null
                        : JsonSerializer.Deserialize<BlueprintDocument>(blueprintJson, DraftBlueprint.Json)
                            ?? throw new InvalidDataException("The current Blueprint could not be restored.");
                }
                draft.Version = checked(draft.Version + 1);
            }

            // Update current draft.
            draft.DraftJson = draftJson;
 rashmina-integration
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

            RotateToken(draft);
            AddDraftVersion(draft, blueprintForVersion, blueprintJson);
            await PersistDraftAsync(cancellationToken);
            return draft;
        }

        return blueprint is null
            ? await PersistAsync()
            : await WithProjectReviewLockAsync(projectId, PersistAsync, cancellationToken);
    }

    private static bool StudioProjectionChanged(string previous, string next)
    {
        using var oldDraft = JsonDocument.Parse(previous);
        using var newDraft = JsonDocument.Parse(next);
        return oldDraft.RootElement.TryGetProperty("studioBlueprintMapped", out var marker) &&
            marker.ValueKind == JsonValueKind.True &&
            oldDraft.RootElement.TryGetProperty("studioV7", out var oldStudio) &&
            (!newDraft.RootElement.TryGetProperty("studioV7", out var newStudio) ||
                !JsonElement.DeepEquals(oldStudio, newStudio));
    }

    // Review storage is authoritative; client-supplied confirmation fields are not proof.
    // Read checks deliberately fail closed. Save/approval callers hold the provider's
    // project-scoped transaction lock while these authoritative records are read.
    private async Task RequireConfirmationsAsync(Guid projectId, BlueprintDocument blueprint,
        CancellationToken cancellationToken)
    {
        if ((await CheckConfirmationsAsync(projectId, blueprint, cancellationToken)).Count != 0)
            throw new InvalidOperationException("Blueprint confirmation does not match the current project review record.");
    }
 develop

    private async Task<List<BlueprintValidationIssue>> CheckConfirmationsAsync(Guid projectId,
        BlueprintDocument blueprint, CancellationToken cancellationToken)
    {
        var issues = new List<BlueprintValidationIssue>();
        if (blueprint.Requirements is null)
        {
            issues.Add(new("CONFIRMATION_MISMATCH", "$.requirements", "Requirements are required."));
            return issues;
        }
        for (var i = 0; i < blueprint.Requirements.Count; i++)
        {
            var requirement = blueprint.Requirements[i];
            var path = $"$.requirements[{i}]";
            if (requirement is null)
            {
                issues.Add(new("CONFIRMATION_MISMATCH", path, "Invalid requirement."));
                continue;
            }
            if (requirement.Status != "confirmed")
            {
                if (requirement.ConfirmedBy is not null || requirement.ConfirmedAt is not null)
                    issues.Add(new("CONFIRMATION_MISMATCH", path, "Unconfirmed requirements cannot claim confirmation."));
                continue;
            }
            if (string.IsNullOrWhiteSpace(requirement.Id) || requirement.Id.Length > 128 ||
                !Guid.TryParse(requirement.ConfirmedBy, out var actor) || actor == Guid.Empty ||
                requirement.ConfirmedAt is null || requirement.Evidence is null)
            {
                issues.Add(new("CONFIRMATION_MISMATCH", path, "Human confirmation metadata is invalid."));
                continue;
            }
            var snapshot = await reviews.FindAsync(projectId, requirement.Id, cancellationToken);
            var review = snapshot?.Requirement;
            if (snapshot is null || snapshot.ProjectId != projectId || review is null ||
                review.Id != requirement.Id || review.Status != RequirementReviewStatus.Confirmed ||
                review.ConfirmedBy != actor || review.ConfirmedAt != requirement.ConfirmedAt ||
                requirement.Text != review.Title + "\n" + review.Description ||
                review.Evidence.Count != requirement.Evidence.Count ||
                !review.Evidence.Zip(requirement.Evidence).All(pair => pair.Second is not null &&
                    pair.First.SourceId == pair.Second.SourceId && pair.First.Locator == pair.Second.Locator &&
                    pair.First.Quote == pair.Second.Quote))
                issues.Add(new("CONFIRMATION_MISMATCH", path, "Requirement does not match the current confirmed review."));
        }
        return issues;
    }

    private async Task<ProjectDraft> GetRequiredDraftAsync(Guid projectId, Guid expectedToken, CancellationToken cancellationToken)
    {
        var draft = await db.ProjectDrafts.SingleOrDefaultAsync(x => x.ProjectId == projectId, cancellationToken)
            ?? throw new KeyNotFoundException("The project has no draft.");
        RequireToken(draft, expectedToken);
        return draft;
    }

rashmina-integration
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

    private Task<DesignDraftVersion> GetCurrentVersionAsync(ProjectDraft draft, CancellationToken cancellationToken) =>
        db.DesignDraftVersions.AsNoTracking().SingleAsync(
            version => version.ProjectDraftId == draft.Id && version.Version == draft.Version, cancellationToken);

    private void AddDraftVersion(ProjectDraft draft, BlueprintDocument? blueprint, string? blueprintJson)
    {
        var version = new DesignDraftVersion
        {
            ProjectDraftId = draft.Id,
            ProjectId = draft.ProjectId,
            Version = draft.Version,
            DraftJson = draft.DraftJson,
            BlueprintJson = blueprintJson,
            BasedOnRevisionId = draft.BasedOnRevisionId,
            SavedAt = draft.UpdatedAtUtc
        };
        db.DesignDraftVersions.Add(version);
        if (blueprint is not null && DraftBlueprint.Validate(blueprint).Count == 0)
            DraftBlueprint.AddGraph(db, version.Id, blueprint);
    }

    private async Task PersistDraftAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            db.ChangeTracker.Clear();
            throw new DbUpdateConcurrencyException("The draft changed while saving. Reload and retry.", exception);
        }
    }

    private async Task<T> WithProjectReviewLockAsync<T>(
        Guid projectId, Func<Task<T>> action, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await AcquireProjectReviewLockAsync(projectId, cancellationToken);
            return await action();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await AcquireProjectReviewLockAsync(projectId, cancellationToken);
            var result = await action();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private async Task AcquireProjectReviewLockAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var provider = db.Database.ProviderName;
        if (provider?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({ProjectReviewLock.PostgreSqlKey(projectId)});",
 develop
                cancellationToken);
            return;
        }

        if (provider?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true)
        {
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = """
                DECLARE @lock_result int;
                EXEC @lock_result = sys.sp_getapplock
                    @Resource = @lock_resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 15000;
                SELECT @lock_result;
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@lock_resource";
            parameter.Value = ProjectReviewLock.SqlServerResource(projectId);
            command.Parameters.Add(parameter);
            var result = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            if (result < 0)
                throw new TimeoutException("Could not acquire the project requirement-review lock.");
        }
    }

    private static void RequireToken(ProjectDraft draft, Guid? expectedToken)
    {
        if (expectedToken != draft.ConcurrencyToken)
            throw new DbUpdateConcurrencyException("The draft changed. Reload and retry.");
    }

    private static void EnsureOpen(ProjectDraft draft)
    {
        if (draft.ApprovedRevisionId.HasValue)
            throw new InvalidOperationException("Start a new draft from the approved revision before editing.");
    }

    private static void RotateToken(ProjectDraft draft)
    {
        draft.ConcurrencyToken = Guid.NewGuid();
        draft.UpdatedAtUtc = DateTime.UtcNow;
    }

    private static void RequireDraftJson(string draftJson)
    {
        if (string.IsNullOrWhiteSpace(draftJson) || draftJson.Length > 2_000_000)
            throw new ArgumentException("A draft JSON object of at most 2,000,000 characters is required.", nameof(draftJson));

        try
        {
            using var document = JsonDocument.Parse(draftJson, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 32
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("The draft must be a JSON object.", nameof(draftJson));
            if (document.RootElement.TryGetProperty("guidedBuilder", out var builderElement))
            {
                var builder = builderElement.Deserialize<GuidedBuilderDocument>(DraftBlueprint.Json)
                    ?? throw new ArgumentException("The guided builder document is required.", nameof(draftJson));
                GuidedBuilderValidator.RequireValid(builder);
            }
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("The draft must contain valid JSON.", nameof(draftJson), exception);
        }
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
