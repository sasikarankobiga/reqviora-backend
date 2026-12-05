# Database migration guide

## Current migration state

At baseline `c58c91d`, the repository has 28 PostgreSQL migrations and 25 SQL Server migrations. Both EF snapshots report no pending model change.

Verification commands (read-only model comparison):

```powershell
dotnet tool restore
dotnet ef migrations has-pending-model-changes --no-build `
  --project src/Reqviora.Infrastructure `
  --startup-project src/Reqviora.Api `
  --context ReqvioraDbContext

$env:REQVIORA_SQLSERVER_CONNECTION = '<authorized tooling connection>'
dotnet ef migrations has-pending-model-changes --no-build `
  --project src/Reqviora.SqlServer.Persistence `
  --startup-project src/Reqviora.SqlServer.Persistence `
  --context SqlServerReqvioraDbContext
```

The local audit used a non-secret localhost placeholder for the SQL Server model-only command; it did not connect to or mutate a database.

## Safe procedure

1. Fetch the exact branch/commit and verify a clean working tree.
2. Back up according to the environment owner's approved policy. Do not claim a backup or restore without executing and verifying it.
3. Copy/restore production-shaped data into an isolated authorized staging database.
4. Compare `dotnet ef migrations list` with `__EFMigrationsHistory` and the deployment SQL inventory.
5. Review every pending migration's `Up` and provider-specific SQL for locks, data conversion, defaults, backfills, constraints, indexes, RLS, grants, and irreversible `Down` behavior.
6. Run `has-pending-model-changes` for both providers.
7. Apply to isolated staging only, then run native migration, concurrency, RLS/privilege, API authorization, health, and performance checks.
8. Verify rollback/restore using a separate isolated target where applicable.
9. Obtain the required human approval before applying to the existing Supabase database.

## Apply commands after approval

PostgreSQL (use a direct connection, not a transaction-mode pooler):

```powershell
dotnet ef database update `
  --project src/Reqviora.Infrastructure `
  --startup-project src/Reqviora.Api `
  --context ReqvioraDbContext
```

SQL Server:

```powershell
dotnet ef database update `
  --project src/Reqviora.SqlServer.Persistence `
  --startup-project src/Reqviora.SqlServer.Persistence `
  --context SqlServerReqvioraDbContext
```

Never run either command against an unverified shared/production connection.

## PostgreSQL security migration

`20261204130000_HardenRemainingPrivateTables` enables RLS and revokes table privileges from `PUBLIC`, `anon`, `authenticated`, and `service_role` for private billing, AI-usage, privacy, rate-limit, and storage-review tables. Its `Down` intentionally keeps these protections. Confirm policies/grants in staging with the exact roles used by the approved deployment; application access uses the database connection identity, not Supabase client-table access.

## Diagnostics

- Migration history mismatch: stop; compare commit, provider, migrations assembly, and history rows before generating anything.
- Pending model changes: stop; do not create a blind migration. Identify the entity/configuration difference and generate matching provider migrations only after review.
- Long locks or timeouts: cancel safely where possible, inspect database activity, restore staging, and redesign the migration. Do not retry destructive DDL blindly.
- RLS/privilege denial: verify the intended application role and grants. Do not disable RLS to make a test pass.
