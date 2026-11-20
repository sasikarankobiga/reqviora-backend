
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reqviora.Infrastructure.Persistence;
using Reqviora.Infrastructure.Services;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public class DesignDraftVersionTests
{
    private static async Task<(
        SqliteConnection Connection,
        ReqvioraDbContext Context)> CreateDatabaseAsync()
    {
        var connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=False");

        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ReqvioraDbContext>()
            .UseSqlite(connection)
            .Options;

        var context = new ReqvioraDbContext(options);
        await context.Database.EnsureCreatedAsync();

        return (connection, context);
    }

    // TEST 1 - First save creates revision 1.
    [Fact]
    public async Task SaveAsync_FirstSave_CreatesRevisionOne()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);
        var projectId = Guid.NewGuid();

        var draft = await service.SaveAsync(
            projectId, "{\"step\":1}", null);

        var revision = await context.DesignDraftVersions
            .SingleAsync();

        Assert.Equal(draft.Id, revision.ProjectDraftId);
        Assert.Equal(projectId, revision.ProjectId);
        Assert.Equal(1, revision.Version);
        Assert.Equal("{\"step\":1}", revision.DraftJson);
        Assert.Null(revision.BasedOnRevisionId);
    }

    // TEST 2 - Second save creates a linked revision.
    [Fact]
    public async Task SaveAsync_SecondSave_CreatesRevisionTwo()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);
        var projectId = Guid.NewGuid();

        var first = await service.SaveAsync(
            projectId, "{\"step\":1}", null);

        var firstRevision = await context.DesignDraftVersions
            .SingleAsync();

        await service.SaveAsync(
            projectId, "{\"step\":2}", first.ConcurrencyToken);

        var revisions = await context.DesignDraftVersions
            .OrderBy(r => r.Version)
            .ToListAsync();

        Assert.Equal(2, revisions.Count);
        Assert.Equal(2, revisions[1].Version);
        Assert.Equal(firstRevision.Id,
            revisions[1].BasedOnRevisionId);
    }

    // TEST 3 - Old revision JSON must remain unchanged.
    [Fact]
    public async Task SaveAsync_Update_PreservesOldRevision()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);
        var projectId = Guid.NewGuid();

        var draft = await service.SaveAsync(
            projectId, "{\"step\":1}", null);

        await service.SaveAsync(
            projectId, "{\"step\":2}", draft.ConcurrencyToken);

        var oldRevision = await service.GetRevisionAsync(
            projectId, 1);

        Assert.NotNull(oldRevision);
        Assert.Equal("{\"step\":1}", oldRevision.DraftJson);
    }

    // TEST 4 - History is returned newest first.
    [Fact]
    public async Task GetHistoryAsync_ReturnsNewestFirst()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);
        var projectId = Guid.NewGuid();

        var draft = await service.SaveAsync(
            projectId, "{\"step\":1}", null);

        draft = await service.SaveAsync(
            projectId, "{\"step\":2}", draft.ConcurrencyToken);

        await service.SaveAsync(
            projectId, "{\"step\":3}", draft.ConcurrencyToken);

        var history = await service.GetHistoryAsync(projectId);

        Assert.Equal(3, history.Count);
        Assert.Equal(3, history[0].Version);
        Assert.Equal(2, history[1].Version);
        Assert.Equal(1, history[2].Version);
    }

    // TEST 5 - A specific revision can be retrieved.
    [Fact]
    public async Task GetRevisionAsync_ReturnsRequestedVersion()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);
        var projectId = Guid.NewGuid();

        var draft = await service.SaveAsync(
            projectId, "{\"step\":1}", null);

        await service.SaveAsync(
            projectId, "{\"step\":2}", draft.ConcurrencyToken);

        var revision = await service.GetRevisionAsync(
            projectId, 1);

        Assert.NotNull(revision);
        Assert.Equal(1, revision.Version);
        Assert.Equal("{\"step\":1}", revision.DraftJson);
    }

    // TEST 6 - Stale token must not create history.
    [Fact]
    public async Task SaveAsync_StaleToken_DoesNotCreateRevision()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);
        var projectId = Guid.NewGuid();

        var draft = await service.SaveAsync(
            projectId, "{\"step\":1}", null);

        var oldToken = draft.ConcurrencyToken;

        await service.SaveAsync(
            projectId, "{\"step\":2}", oldToken);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => service.SaveAsync(
                projectId, "{\"step\":3}", oldToken));

        Assert.Equal(2,
            await context.DesignDraftVersions.CountAsync());
    }

    // TEST 7 - Invalid JSON must be rejected.
    [Fact]
    public async Task SaveAsync_InvalidJson_ThrowsArgumentException()
    {
        var (connection, context) = await CreateDatabaseAsync();
        await using var dbConnection = connection;
        await using var dbContext = context;

        var service = new ProjectDraftService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SaveAsync(
                Guid.NewGuid(), "{invalid json}", null));

        Assert.Empty(await context.DesignDraftVersions.ToListAsync());
    }
}
