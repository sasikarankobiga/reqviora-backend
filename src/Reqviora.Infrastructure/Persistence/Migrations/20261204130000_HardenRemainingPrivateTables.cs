using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.Infrastructure.Persistence.Migrations
{
    public partial class HardenRemainingPrivateTables : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $private_tables$
                DECLARE
                    table_name text;
                    role_name text;
                BEGIN
                    FOREACH table_name IN ARRAY ARRAY[
                        'PaymentAuditRecords', 'PaymentOrders', 'PaymentRefunds',
                        'PaymentTransactions', 'ProjectEntitlements', 'ProjectPricing',
                        'AiUsageAttempts', 'PrivacyRequests', 'RateLimitBuckets',
                        'StorageOrphanObservations', 'StorageOrphanEvents']
                    LOOP
                        EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', table_name);
                        EXECUTE format('REVOKE ALL ON TABLE public.%I FROM PUBLIC', table_name);
                        FOR role_name IN SELECT rolname::text FROM pg_catalog.pg_roles
                            WHERE rolname IN ('anon', 'authenticated', 'service_role')
                        LOOP
                            EXECUTE format('REVOKE ALL ON TABLE public.%I FROM %I', table_name, role_name);
                        END LOOP;
                    END LOOP;
                END;
                $private_tables$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally retain RLS and revoked grants on downgrade.
            // Existing environments may already have these protections independently.
        }
    }
}
