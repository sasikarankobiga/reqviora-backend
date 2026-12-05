# RLS access-control report

Status: source and isolated test design verified; live database verification blocked by missing authorized disposable PostgreSQL/Supabase infrastructure.

The follow-up adds `tools/database/verify-postgres-security-readonly.sql` and runs it in CI against the ephemeral PostgreSQL service. The script is metadata-only and read-only; it reports grants/policies and does not simulate PostgREST/Data API JWT behavior. Local execution was not possible because psql/Docker are unavailable. RLS must still be reported as **not live-database verified** until disposable native tests and the actor matrix below pass.

## Current enforcement model

- ASP.NET Core JWT/session validation and project authorization enforce end-user access at the API.
- EF Core uses one server database identity rather than setting a PostgreSQL role or `auth.uid()` for each application user.
- PostgreSQL RLS and revoked grants are defense in depth against direct Supabase Data API access. The eleven tables in `HardenRemainingPrivateTables` intentionally have no permissive policy.
- `service_role` table grants are also revoked. Supabase service-key requests made through PostgREST must not be assumed to reach these tables. Backend database access must use the approved database identity.

## Automated coverage

`PrivateTableHardeningTests.Postgres_upgrade_closes_remaining_private_table_grants_and_retains_rls` upgrades an isolated native PostgreSQL database when `REQVIORA_TEST_POSTGRES` points to localhost. It asserts all eleven tables have RLS enabled, no `PUBLIC` privilege, and no CRUD/DDL table privilege for `anon`, `authenticated`, or `service_role`.

API integration coverage verifies owner/member authorization and personal export cross-user exclusion without relying on RLS. This is essential because the server connection may bypass table-owner RLS while API authorization remains the primary user boundary.

## Required live isolated matrix

| Actor/connection | Expected result |
| --- | --- |
| anonymous Data API role | no table privilege/private rows |
| authenticated Data API role, User A or User B JWT | no table privilege/private rows |
| Supabase service-role Data API request | no table privilege/private rows |
| approved backend database identity | required CRUD/migrations only |
| API User A on own project | authorized records only |
| API User A on User B project | denied/not found |
| project viewer/editor | only role-permitted project operations |
| administrator with current admin MFA | only explicitly authorized admin endpoints |

Record SQLSTATE/HTTP status, table, role, and test identity—not tokens, passwords, connection strings, or row contents. Run the matrix only on synthetic isolated data. Until it passes, report RLS as **not database verified**.
