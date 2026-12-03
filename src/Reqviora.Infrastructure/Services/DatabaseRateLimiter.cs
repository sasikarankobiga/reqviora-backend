using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Reqviora.Infrastructure.Persistence;

namespace Reqviora.Infrastructure.Services;

public sealed class DatabaseRateLimiter(ReqvioraDbContext db)
{
    public Task<int> TrimExpiredAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync(db.Database.ProviderName switch
        {
            "Npgsql.EntityFrameworkCore.PostgreSQL" => """
                DELETE FROM "RateLimitBuckets"
                WHERE "Window" < FLOOR(EXTRACT(EPOCH FROM clock_timestamp()))::bigint / 60 - 2
                """,
            "Microsoft.EntityFrameworkCore.SqlServer" => """
                DELETE FROM [RateLimitBuckets]
                WHERE [Window] < DATEDIFF_BIG(second, '19700101', SYSUTCDATETIME()) / 60 - 2
                """,
            _ => throw new NotSupportedException("Database rate limiting requires PostgreSQL or SQL Server.")
        }, ct);

    // A positive result is the number of seconds until the shared window resets.
    public async Task<int> ConsumeAsync(string bucket, int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        if (bucket.Length != 64) throw new ArgumentException("Invalid bucket.", nameof(bucket));
        var connection = db.Database.GetDbConnection();
        var openHere = connection.State != ConnectionState.Open;
        if (openHere) await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandTimeout = 5;
            command.CommandText = db.Database.ProviderName switch
            {
                "Npgsql.EntityFrameworkCore.PostgreSQL" => PostgreSql,
                "Microsoft.EntityFrameworkCore.SqlServer" => SqlServer,
                _ => throw new NotSupportedException("Database rate limiting requires PostgreSQL or SQL Server.")
            };
            AddParameter(command, "@bucket", bucket);
            AddParameter(command, "@limit", limit);
            return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            if (openHere) await db.Database.CloseConnectionAsync();
        }
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        if (value is string) parameter.Size = 64;
        command.Parameters.Add(parameter);
    }

    private const string PostgreSql = """
        WITH instant AS MATERIALIZED (SELECT FLOOR(EXTRACT(EPOCH FROM clock_timestamp()))::bigint AS seconds),
        consumed AS (
            INSERT INTO "RateLimitBuckets" ("Bucket", "Window", "Count")
            SELECT @bucket, seconds / 60, 1 FROM instant
            ON CONFLICT ("Bucket", "Window") DO UPDATE SET "Count" = "RateLimitBuckets"."Count" + 1
            WHERE "RateLimitBuckets"."Count" < @limit
            RETURNING 1
        )
        SELECT CASE WHEN EXISTS (SELECT 1 FROM consumed) THEN 0 ELSE 60 - (seconds % 60) END FROM instant;
        """;

    private const string SqlServer = """
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        DECLARE @seconds bigint = DATEDIFF_BIG(second, '19700101', SYSUTCDATETIME());
        DECLARE @window bigint = @seconds / 60;
        DECLARE @consumed int = 0;
        BEGIN TRANSACTION;
        UPDATE [RateLimitBuckets] WITH (UPDLOCK, HOLDLOCK)
        SET [Count] = [Count] + 1
        WHERE [Bucket] = @bucket AND [Window] = @window AND [Count] < @limit;
        SET @consumed = @@ROWCOUNT;
        IF @consumed = 0 AND NOT EXISTS (
            SELECT 1 FROM [RateLimitBuckets] WITH (UPDLOCK, HOLDLOCK)
            WHERE [Bucket] = @bucket AND [Window] = @window
        )
        BEGIN
            INSERT INTO [RateLimitBuckets] ([Bucket], [Window], [Count]) VALUES (@bucket, @window, 1);
            SET @consumed = 1;
        END;
        COMMIT TRANSACTION;
        SELECT CASE WHEN @consumed = 1 THEN 0 ELSE 60 - (@seconds % 60) END;
        """;
}
