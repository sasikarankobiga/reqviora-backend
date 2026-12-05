# Database migration verification

Evidence date: 2026-12-05. Database status: **source verified; live Supabase not connected**.

No PostgreSQL, SQL Server, or Supabase connection variable was present on the workstation and Docker was unavailable. To avoid reading or changing a shared database, this work did not connect to Supabase, query `__EFMigrationsHistory`, or apply migrations. Applied/pending status is therefore blocked pending an explicitly authorized disposable target.

Added `tools/database/verify-postgres-security-readonly.sql`, a psql verifier that starts a read-only transaction and inspects database identity, role flags, EF migration-history presence/content, RLS flags, effective CRUD grants, policies, constraints and indexes for the protected tables. It does not query application rows or change schema/data. CI runs it against its disposable PostgreSQL service. It has not been executed on this workstation (psql/Docker unavailable); passing CI output is required before claiming the script was run successfully. No live Supabase connection or migration was performed.

## `20261204130000_HardenRemainingPrivateTables`

The PostgreSQL-only migration loops over exactly these eleven tables:

`PaymentAuditRecords`, `PaymentOrders`, `PaymentRefunds`, `PaymentTransactions`, `ProjectEntitlements`, `ProjectPricing`, `AiUsageAttempts`, `PrivacyRequests`, `RateLimitBuckets`, `StorageOrphanObservations`, and `StorageOrphanEvents`.

For each table it:

1. enables row-level security;
2. revokes all table privileges from `PUBLIC`;
3. revokes all table privileges from each existing `anon`, `authenticated`, and `service_role` role.

It creates no RLS policy. That is intentional for the current architecture: ASP.NET Core owns user authorization and uses a server database connection; application users are not mapped to Supabase `auth.uid()`. These tables must not be exposed through the Supabase Data API. A connection that owns the tables or has an explicitly approved server role can continue to access them; a backend connection that uses one of the revoked API roles will break. The migration's `Down` intentionally retains the hardening.

The migration changes grants/RLS only. It does not alter foreign keys or indexes. Current table schema, foreign keys, indexes, actual owner, application connection identity, and live grants require the disposable-database queries below.

## Safe verification procedure

1. Obtain written confirmation that the target is isolated and disposable; record project reference, database host fingerprint, and operator without recording credentials.
2. Connect with verified TLS. Record `current_database()`, `current_user`, `session_user`, server version, and whether the role is superuser or bypasses RLS.
3. Query `__EFMigrationsHistory` and run `dotnet ef migrations list`; do not apply anything until the intended database and pending set are confirmed.
4. If `20261204130000_HardenRemainingPrivateTables` is already present, do not reapply it. Inspect live metadata and run access tests.
5. If pending, restore a recent sanitized backup into this isolated target, apply only reviewed pending migrations, and retain before/after metadata evidence.
6. Query `pg_class.relrowsecurity`, `pg_policy`, `information_schema.role_table_grants`, `pg_roles`, constraints, and indexes for all eleven tables.
7. Exercise the same database identity and connection mode used by the backend. Confirm normal backend transactions succeed and Supabase Data API roles have no table access.
8. Run native PostgreSQL tests, two-user API isolation, concurrency, pool/timeout/retry, health checks, and backup/restore before promotion.

Do not add permissive policies to make Data API tests pass. If direct client access becomes an approved requirement, design narrowly scoped policies using a documented identity mapping in a separate reviewed change.

## New lifecycle migration

This branch adds `AddAccountDeletionExecutionLifecycle` for PostgreSQL and SQL Server. It adds nullable scheduling/lease/completion fields, an attempt counter, a bounded failure code, and a queue lookup index to `PrivacyRequests`; it deletes no data and does not enable execution. Provider model snapshots are generated and checked in. Live application remains gated by `Privacy:DeletionExecutionEnabled=false` by default and by a production executor that returns `policy_not_approved` without deleting data.

## Reliability source review

- A `DbContext.SaveChangesAsync` call is transactional for its unit of work; multi-step services additionally use explicit transactions where required.
- Optimistic concurrency tokens and unique constraints protect privacy slots, invitations, drafts, storage review, billing, and other contested state. Foreign keys are modelled for both providers.
- Readiness includes a database context check and review-schema check; it correctly returns unhealthy when the database is unavailable.
- ADO.NET pooling, connect timeout, and command timeout are supplied by the deployment connection string. Production guidance requires bounded values and verified TLS.
- The current `UseNpgsql`/`UseSqlServer` registration does not enable provider-level automatic execution-strategy retries. Adding retries without workload evidence could replay non-idempotent units, so no blanket retry was introduced. Transient recovery must be tested per idempotent operation against the isolated target.
- Connection-pool saturation, server connection counts, transaction isolation, lock contention, query plans, and database CPU were not observable without the isolated native database and remain release blockers.
