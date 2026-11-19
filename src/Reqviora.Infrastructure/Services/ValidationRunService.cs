
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class ValidationRunService
{
    private readonly ReqvioraDbContext _dbContext;

    public ValidationRunService(ReqvioraDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // Task 7 - Start Validation Run
    public async Task<ValidationRun> StartAsync(
        Guid projectId,
        Guid blueprintVersionId,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty ||
            blueprintVersionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Project ID and Blueprint Version ID are required.");
        }

        var projectExists = await _dbContext.Projects
            .AnyAsync(
                p => p.Id == projectId,
                cancellationToken);

        if (!projectExists)
        {
            throw new InvalidOperationException(
                "Project not found.");
        }

        var versionExists = await _dbContext.BlueprintVersions
            .AnyAsync(
                version =>
                    version.Id == blueprintVersionId &&
                    _dbContext.Blueprints.Any(blueprint =>
                        blueprint.Id == version.BlueprintId &&
                        blueprint.ProjectId == projectId),
                cancellationToken);

        if (!versionExists)
        {
            throw new InvalidOperationException(
                "Blueprint Version does not belong to the project.");
        }

        var run = new ValidationRun
        {
            ProjectId = projectId,
            BlueprintVersionId = blueprintVersionId,
            Status = "Pending",
            StartedAtUtc = DateTime.UtcNow
        };

        _dbContext.ValidationRuns.Add(run);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return run;
    }

    // Task 7 - Add Validation Finding
    public async Task<ValidationFinding> AddFindingAsync(
        Guid validationRunId,
        string ruleCode,
        string severity,
        string message,
        string? targetPath = null,
        CancellationToken cancellationToken = default)
    {
        if (validationRunId == Guid.Empty)
        {
            throw new ArgumentException(
                "Validation Run ID is required.");
        }

        if (string.IsNullOrWhiteSpace(ruleCode) ||
            string.IsNullOrWhiteSpace(severity) ||
            string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException(
                "Rule code, severity and message are required.");
        }

        ruleCode = ruleCode.Trim();
        severity = severity.Trim();
        message = message.Trim();
        targetPath = targetPath?.Trim();

        if (ruleCode.Length > 50 ||
            severity.Length > 20 ||
            message.Length > 2000 ||
            targetPath?.Length > 1000)
        {
            throw new ArgumentException(
                "Validation finding exceeds allowed field lengths.");
        }

        if (severity is not ("Error" or "Warning" or "Info"))
        {
            throw new ArgumentException(
                "Severity must be Error, Warning or Info.");
        }

        var run = await _dbContext.ValidationRuns
            .SingleOrDefaultAsync(
                r => r.Id == validationRunId,
                cancellationToken);

        if (run is null)
        {
            throw new InvalidOperationException(
                "Validation Run not found.");
        }

        if (run.Status == "Completed" || run.Status == "Failed")
        {
            throw new InvalidOperationException(
                "Cannot add findings to a finished validation run.");
        }

        var finding = new ValidationFinding
        {
            ValidationRunId = validationRunId,
            RuleCode = ruleCode,
            Severity = severity,
            Message = message,
            TargetPath = targetPath,
            CreatedAtUtc = DateTime.UtcNow
        };

        _dbContext.ValidationFindings.Add(finding);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return finding;
    }

    // Task 7 - Complete or Fail Validation Run
    public async Task<ValidationRun> CompleteAsync(
        Guid validationRunId,
        bool succeeded,
        CancellationToken cancellationToken = default)
    {
        if (validationRunId == Guid.Empty)
        {
            throw new ArgumentException(
                "Validation Run ID is required.");
        }

        var run = await _dbContext.ValidationRuns
            .SingleOrDefaultAsync(
                r => r.Id == validationRunId,
                cancellationToken);

        if (run is null)
        {
            throw new InvalidOperationException(
                "Validation Run not found.");
        }

        if (run.Status == "Completed" || run.Status == "Failed")
        {
            throw new InvalidOperationException(
                "Validation Run is already finished.");
        }

        run.Status = succeeded ? "Completed" : "Failed";

        run.CompletedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        return run;
    }
}
