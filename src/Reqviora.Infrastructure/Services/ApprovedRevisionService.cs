
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class ApprovedRevisionService
{
    private readonly ReqvioraDbContext _dbContext;

    public ApprovedRevisionService(ReqvioraDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ApprovedRevision> CreateSnapshotAsync(
        Guid approvalId,
        Guid blueprintVersionId,
        CancellationToken cancellationToken = default)
    {
        if (approvalId == Guid.Empty ||
            blueprintVersionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Approval ID and Blueprint Version ID are required.");
        }

        var approval = await _dbContext.Approvals
            .AsNoTracking()
            .SingleOrDefaultAsync(
                a => a.Id == approvalId,
                cancellationToken);

        if (approval is null)
        {
            throw new InvalidOperationException(
                "Approval not found.");
        }

        if (approval.Status != "Approved")
        {
            throw new InvalidOperationException(
                "Approval must be Approved before creating a snapshot.");
        }

        var version = await _dbContext.BlueprintVersions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                v => v.Id == blueprintVersionId,
                cancellationToken);

        if (version is null)
        {
            throw new InvalidOperationException(
                "Blueprint Version not found.");
        }

        var blueprint = await _dbContext.Blueprints
            .AsNoTracking()
            .SingleOrDefaultAsync(
                b => b.Id == version.BlueprintId,
                cancellationToken);

        if (blueprint is null ||
            blueprint.ProjectId != approval.ProjectId)
        {
            throw new InvalidOperationException(
                "Blueprint Version does not belong to the approved project.");
        }

        var existing = await _dbContext
            .Set<ApprovedRevision>()
            .SingleOrDefaultAsync(
                r => r.ApprovalId == approvalId,
                cancellationToken);

        if (existing is not null)
        {
            if (existing.BlueprintVersionId != blueprintVersionId)
            {
                throw new InvalidOperationException(
                    "This approval already has a different snapshot.");
            }

            return existing;
        }

        var revision = new ApprovedRevision
        {
            ProjectId = approval.ProjectId,
            BlueprintVersionId = blueprintVersionId,
            ApprovalId = approvalId,
            SnapshotJson = version.DefinitionJson,
            ApprovedAtUtc = DateTime.UtcNow
        };

        _dbContext.Set<ApprovedRevision>().Add(revision);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return revision;
    }
}
