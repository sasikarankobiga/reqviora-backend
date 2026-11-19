
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class ValidationRunServiceTests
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
    public async Task StartAsync_ValidProject_CreatesRun()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var project = new Project
        {
            Name = "Student Management"
        };

        var blueprint = new Blueprint
        {
            ProjectId = project.Id,
            Name = "Student Blueprint"
        };

        var version = new BlueprintVersion
        {
            BlueprintId = blueprint.Id,
            VersionNumber = 1
        };

        db.Projects.Add(project);
        db.Blueprints.Add(blueprint);
        db.BlueprintVersions.Add(version);
        await db.SaveChangesAsync();

        var service = new ValidationRunService(db);

        var result = await service.StartAsync(
            project.Id, version.Id);

        Assert.Equal("Pending", result.Status);
        Assert.Equal(project.Id, result.ProjectId);
        Assert.Equal(version.Id, result.BlueprintVersionId);
        Assert.Single(await db.ValidationRuns.ToListAsync());
    }

    [Fact]
    public async Task StartAsync_WrongProject_ThrowsException()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var project = new Project { Name = "Project A" };

        var blueprint = new Blueprint
        {
            ProjectId = Guid.NewGuid(),
            Name = "Other Project Blueprint"
        };

        var version = new BlueprintVersion
        {
            BlueprintId = blueprint.Id,
            VersionNumber = 1
        };

        db.Projects.Add(project);
        db.Blueprints.Add(blueprint);
        db.BlueprintVersions.Add(version);
        await db.SaveChangesAsync();

        var service = new ValidationRunService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.StartAsync(project.Id, version.Id));
    }

    [Fact]
    public async Task AddFindingAsync_ValidFinding_Saves()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var run = new ValidationRun
        {
            ProjectId = Guid.NewGuid(),
            BlueprintVersionId = Guid.NewGuid(),
            Status = "Pending"
        };

        db.ValidationRuns.Add(run);
        await db.SaveChangesAsync();

        var service = new ValidationRunService(db);

        var finding = await service.AddFindingAsync(
            run.Id,
            "NAV001",
            "Error",
            "Login button has no navigation.");

        Assert.Equal(run.Id, finding.ValidationRunId);
        Assert.Equal("Error", finding.Severity);
        Assert.Single(await db.ValidationFindings.ToListAsync());
    }

    [Fact]
    public async Task CompleteAsync_ValidRun_UpdatesStatus()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var run = new ValidationRun
        {
            ProjectId = Guid.NewGuid(),
            BlueprintVersionId = Guid.NewGuid(),
            Status = "Pending"
        };

        db.ValidationRuns.Add(run);
        await db.SaveChangesAsync();

        var service = new ValidationRunService(db);

        var result = await service.CompleteAsync(run.Id, true);

        Assert.Equal("Completed", result.Status);
        Assert.NotNull(result.CompletedAtUtc);
    }

    [Fact]
    public async Task AddFindingAsync_AfterCompletion_ThrowsException()
    {
        var (connection, db) = await CreateDbAsync();
        await using var conn = connection;
        await using var context = db;

        var run = new ValidationRun
        {
            ProjectId = Guid.NewGuid(),
            BlueprintVersionId = Guid.NewGuid(),
            Status = "Completed"
        };

        db.ValidationRuns.Add(run);
        await db.SaveChangesAsync();

        var service = new ValidationRunService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AddFindingAsync(
                run.Id,
                "NAV001",
                "Error",
                "Missing navigation"));
    }
}
