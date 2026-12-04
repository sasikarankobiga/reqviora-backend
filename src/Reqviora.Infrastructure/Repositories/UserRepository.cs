using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Reqviora.Application.Features.Authentication.Interfaces;
using Reqviora.Domain.Entities;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Repositories;

public sealed class UserRepository(ReqvioraDbContext dbContext) : IUserRepository
{
    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        dbContext.Users.SingleOrDefaultAsync(user => user.NormalizedEmail == email, cancellationToken);

    public Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        dbContext.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public Task<RefreshToken?> GetRefreshTokenByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default) =>
        dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

    public async Task RevokeRefreshSessionAsync(Guid userId, string tokenHash, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? current = tokenHash;
        while (current is not null && visited.Add(current))
        {
            var row = dbContext.RefreshTokens.Where(token => token.UserId == userId && token.TokenHash == current);
            // Rotation updates the predecessor and inserts its successor in one save. If rotation wins
            // this conditional write, read the newly committed successor and continue down the chain.
            var revoked = await row.Where(token => token.RevokedAt == null)
                .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);
            if (revoked == 1)
                return;

            current = await row.Select(token => token.ReplacedByTokenHash).SingleOrDefaultAsync(cancellationToken);
        }
    }

    public async Task<bool> TryCreateAsync(User user, CancellationToken cancellationToken = default)
    {
        dbContext.Users.Add(user);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsDuplicateEmail(exception))
        {
            dbContext.Entry(user).State = EntityState.Detached;
            return false;
        }
    }

    private static bool IsDuplicateEmail(DbUpdateException exception) =>
        exception.InnerException switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "IX_Users_NormalizedEmail" } => true,
            SqlException { Number: 2601 or 2627 } sql =>
                sql.Message.Contains("'IX_Users_NormalizedEmail'", StringComparison.Ordinal),
            _ => false
        };

    public async Task AddRefreshTokenAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default) =>
        await dbContext.RefreshTokens.AddAsync(refreshToken, cancellationToken);
}
