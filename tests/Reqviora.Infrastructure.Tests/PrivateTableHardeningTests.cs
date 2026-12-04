using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class PrivateTableHardeningTests
{
    [NativeRegistrationDatabaseFact]
    public async Task Postgres_upgrade_closes_remaining_private_table_grants_and_retains_rls()
    {
        if (!PersistenceDatabase.Providers().Any(x => (string)x[0] == "postgres"))
            return;

        await using var database = await PersistenceDatabase.CreateAsync("postgres", "AddStorageOrphanTransitionHistory");
        await using var db = database.Open();

        // Simulate a pre-hardening installation with a stale public grant.
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE public."AiUsageAttempts" DISABLE ROW LEVEL SECURITY;
            GRANT SELECT ON TABLE public."AiUsageAttempts" TO PUBLIC;
            """);
        await db.Database.MigrateAsync();

        await db.Database.OpenConnectionAsync();
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = """
            SELECT c.relname, c.relrowsecurity,
                   EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl, acldefault('r', c.relowner))) a
                           WHERE a.grantee = 0),
                   EXISTS (SELECT 1 FROM pg_roles r
                           WHERE r.rolname IN ('anon', 'authenticated', 'service_role')
                           AND has_table_privilege(r.oid, c.oid, 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER'))
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind = 'r'
              AND c.relname IN ('PaymentAuditRecords', 'PaymentOrders', 'PaymentRefunds',
                    'PaymentTransactions', 'ProjectEntitlements', 'ProjectPricing',
                    'AiUsageAttempts', 'PrivacyRequests', 'RateLimitBuckets',
                    'StorageOrphanObservations', 'StorageOrphanEvents')
            """;
        await using var reader = await cmd.ExecuteReaderAsync();
        var count = 0;
        while (await reader.ReadAsync())
        {
            var table = reader.GetString(0);
            Assert.True(reader.GetBoolean(1), $"{table}: RLS disabled");
            Assert.False(reader.GetBoolean(2), $"{table}: PUBLIC grant exists");
            Assert.False(reader.GetBoolean(3), $"{table}: Data API role has a grant");
            count++;
        }
        Assert.Equal(11, count);
    }
}
