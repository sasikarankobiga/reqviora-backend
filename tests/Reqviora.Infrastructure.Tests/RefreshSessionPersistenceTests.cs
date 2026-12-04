using Microsoft.EntityFrameworkCore;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Repositories;

namespace Reqviora.Infrastructure.Tests;

public sealed class RefreshSessionPersistenceTests
{
    [Theory]
    [MemberData(nameof(PersistenceDatabase.Providers), MemberType = typeof(PersistenceDatabase))]
    public async Task Revocation_follows_rotations_and_preserves_other_sessions(string provider)
    {
        await using var database = await PersistenceDatabase.CreateAsync(provider);
        await using var db = database.Open();
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Email = "session@example.test", NormalizedEmail = "SESSION@EXAMPLE.TEST",
            DisplayName = "Session test", PasswordHash = "fixture"
        };
        db.Users.Add(user);
        var root = NewToken('a');
        var middle = NewToken('b');
        var current = NewToken('c');
        var other = NewToken('d');
        root.RevokedAt = middle.RevokedAt = now.AddMinutes(-1);
        root.ReplacedByTokenHash = middle.TokenHash;
        middle.ReplacedByTokenHash = current.TokenHash;
        db.RefreshTokens.AddRange(root, middle, current, other);
        await db.SaveChangesAsync();

        var sessions = new UserRepository(db);
        await sessions.RevokeRefreshSessionAsync(Guid.NewGuid(), root.TokenHash, now);
        Assert.Null(await ReadRevokedAt(current));
        await sessions.RevokeRefreshSessionAsync(user.Id, root.TokenHash, now);
        await sessions.RevokeRefreshSessionAsync(user.Id, root.TokenHash, now.AddMinutes(1));
        Assert.NotNull(await ReadRevokedAt(current));
        Assert.Null(await ReadRevokedAt(other));

        RefreshToken NewToken(char hash) => new()
        {
            UserId = user.Id, TokenHash = new string(hash, 64), ExpiresAt = now.AddDays(1)
        };

        Task<DateTimeOffset?> ReadRevokedAt(RefreshToken entry) => db.RefreshTokens.AsNoTracking()
            .Where(token => token.Id == entry.Id).Select(token => token.RevokedAt).SingleAsync();
    }
}
