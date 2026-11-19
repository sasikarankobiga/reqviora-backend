
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class ApprovedRevisionServiceTests
{
    private static async Task<(
        SqliteConnection Connection,
        ReqvioraDbContext Db)> CreateDbAsync()
    {
        var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=False");

        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ReqvioraDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new ReqvioraDbContext(options);
        await db.Database.EnsureCreatedAsync();

        return (connection, db);
    }

    [Fact]
    public async Task ApprovedSnapshot_CreatedSuccessfully()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var projectId = Guid.NewGuid();

        var approval = new Approval
        {
            ProjectId = projectId,
            ReviewerId = Guid.NewGuid(),
            Status = "Approved"
        };

        var blueprint = new Blueprint
        {
            ProjectId = projectId,
            Name = "Student Management"
        };

        var version = new BlueprintVersion
        {
            BlueprintId = blueprint.Id,
            VersionNumber = 1,
            DefinitionJson = "{\"screens\":[\"Login\"]}"
        };

        db.Approvals.Add(approval);
        db.Blueprints.Add(blueprint);
        db.BlueprintVersions.Add(version);
        await db.SaveChangesAsync();

        var service = new ApprovedRevisionService(db);

        var snapshot = await service.CreateSnapshotAsync(
            approval.Id, version.Id);

        Assert.Equal(version.DefinitionJson, snapshot.SnapshotJson);
        Assert.Equal(approval.Id, snapshot.ApprovalId);
        Assert.Single(await db.ApprovedRevisions.ToListAsync());
    }

    [Fact]
    public async Task PendingApproval_CannotCreateSnapshot()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var approval = new Approval
        {
            ProjectId = Guid.NewGuid(),
            ReviewerId = Guid.NewGuid(),
            Status = "Pending"
        };

        db.Approvals.Add(approval);
        await db.SaveChangesAsync();

        var service = new ApprovedRevisionService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateSnapshotAsync(
                approval.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task ApprovedSnapshot_CannotBeModified()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var snapshot = new ApprovedRevision
        {
            ProjectId = Guid.NewGuid(),
            BlueprintVersionId = Guid.NewGuid(),
            ApprovalId = Guid.NewGuid(),
            SnapshotJson = "{\"version\":1}"
        };

        db.ApprovedRevisions.Add(snapshot);
        await db.SaveChangesAsync();

        snapshot.SnapshotJson = "{\"version\":2}";

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => db.SaveChangesAsync());
    }

    [Fact]
    public async Task ApprovedSnapshot_CannotBeDeleted()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var snapshot = new ApprovedRevision
        {
            ProjectId = Guid.NewGuid(),
            BlueprintVersionId = Guid.NewGuid(),
            ApprovalId = Guid.NewGuid(),
            SnapshotJson = "{\"version\":1}"
        };

        db.ApprovedRevisions.Add(snapshot);
        await db.SaveChangesAsync();

        db.ApprovedRevisions.Remove(snapshot);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DuplicateApproval_ReturnsExistingSnapshot()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var projectId = Guid.NewGuid();

        var approval = new Approval
        {
            ProjectId = projectId,
            ReviewerId = Guid.NewGuid(),
            Status = "Approved"
        };

        var blueprint = new Blueprint
        {
            ProjectId = projectId,
            Name = "Student Management"
        };

        var version = new BlueprintVersion
        {
            BlueprintId = blueprint.Id,
            VersionNumber = 1
        };

        db.Approvals.Add(approval);
        db.Blueprints.Add(blueprint);
        db.BlueprintVersions.Add(version);
        await db.SaveChangesAsync();

        var service = new ApprovedRevisionService(db);

        var first = await service.CreateSnapshotAsync(
            approval.Id, version.Id);

        var second = await service.CreateSnapshotAsync(
            approval.Id, version.Id);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await db.ApprovedRevisions.CountAsync());
    }
}
