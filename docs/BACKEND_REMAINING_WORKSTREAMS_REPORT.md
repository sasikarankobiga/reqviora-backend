# Backend remaining workstreams report

Evidence date: 2026-12-05 (Asia/Colombo)
Branch: `workstreams/backend-remaining-01-02-04-05` from `develop` merge commit `dd6a8e886d512dd9cb755a620b63930f5582dc1d`
Scope: workstreams 01, 02, 04, and 05; backend repository only

## 01 — GitHub and release management

**GitHub verified:** PR [#68](https://github.com/sasikarankobiga/reqviora-backend/pull/68) is merged into `develop` at `dd6a8e886d512dd9cb755a620b63930f5582dc1d`. Its exact head `2b7d1893a30331af91ef7872f598fc384ea92fd5` passed Backend CI [#292](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47479700950); the merge commit passed [#293](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47482208327). The recheck returned no open PRs and no submitted review or requested reviewer for #68. The merge occurred before this branch's work; this report does not assert that an independent approval existed.

**Branch state:** `main` remains `228def0e124d1ce68e629ab9245a18052d466469`. GitHub reports `develop` 297 commits ahead and 0 behind `main`. No release or main synchronization was performed.

**Protection:** the connected account reports repository admin permission, but the GitHub App receives HTTP 403 for both legacy branch-protection reads. Repository rulesets returned empty. Protection is not verified and was not bypassed. Exact admin configuration and validation steps for `main` and `develop`, plus release/tag/hotfix/rollback procedure, are in [RELEASE_STRATEGY.md](RELEASE_STRATEGY.md).

## 02 — Database security and Supabase

**Source verified:** `20261204130000_HardenRemainingPrivateTables` enables RLS and revokes all grants from `PUBLIC` and existing `anon`, `authenticated`, and `service_role` roles on eleven named billing, AI-usage, privacy, rate-limit, and storage-review tables. It creates no policy, matching the server-owned authorization model. The backend must use the approved database identity rather than a revoked Data API role.

**Model verified:** PostgreSQL and SQL Server `has-pending-model-changes` both returned no changes. The new account-deletion lifecycle has provider-specific migrations and an indexed durable queue shape.

**Database verification blocked:** no `REQVIORA_TEST_POSTGRES`, `REQVIORA_TEST_SQLSERVER`, Supabase connection, or Docker runtime was available. No shared/production database was accessed; `__EFMigrationsHistory`, actual applied migrations, live roles, policies, grants, indexes, foreign keys, connection pools, locks, and query plans are not claimed as database verified. The safe execution/query checklist is in [DATABASE_MIGRATION_VERIFICATION.md](DATABASE_MIGRATION_VERIFICATION.md) and the two-user/role matrix is in [RLS_ACCESS_CONTROL_REPORT.md](RLS_ACCESS_CONTROL_REPORT.md).

## 04 — Privacy and data management

**Implemented and locally tested:** commit `2a7c8fb` adds a durable deletion state machine with configurable 1–90 day waiting period (default 30), user cancellation, admin-MFA policy approval, optimistic concurrency, leases, expired-lease recovery, attempts, bounded retry scheduling, sanitized failure codes, completion/failure records, audit transitions, and PostgreSQL/SQL Server migrations.

**Destructive execution remains disabled:** `Privacy:DeletionExecutionEnabled` defaults false. The registered production executor always returns `policy_not_approved` and deletes nothing; receipts therefore report `ExecutionEnabled=false`. Success/retry/block behavior is tested through injected isolated executors only. Enabling the flag alone cannot erase data.

**Ownership transfer:** no silent `OwnerId` mutation or endpoint was added. [PROJECT_OWNERSHIP_TRANSFER.md](PROJECT_OWNERSHIP_TRANSFER.md) defines the proposed transaction, invariants, audit/outbox behavior, and the owner/legal decisions that block implementation.

**Policy status:** [PRIVACY_POLICY_DRAFT.md](PRIVACY_POLICY_DRAFT.md) and [DATA_RETENTION_POLICY.md](DATA_RETENTION_POLICY.md) reflect actual behavior and remain explicitly unapproved engineering drafts. Notification wording/delivery, legal holds, provider deletion, backup propagation, shared ownership, retained billing/security/audit records, and final destructive checkpoints require approval.

**Personal export:** the #68 implementation and tests cover profile/account, owned projects and requirements, owned document metadata and extracted segments, privacy history, and user-scoped security audit history. Cross-user records, password hashes, and token hashes are excluded. Focused privacy tests passed 3/3.

## 05 — Performance and reliability

**Harness implemented:** [Invoke-BackendLoad.ps1](../tools/performance/Invoke-BackendLoad.ps1) records request counts, errors, RPS, mean/p50/p95/p99/max latency, status codes, and optional process CPU/working set. Non-loopback targets are rejected unless explicitly selected as isolated.

**Local Release liveness:** after five warm-ups, controlled 5/10/25/50-user batches returned 90/90 HTTP 200. p99 was 2.58, 1.86, 4.17, and 6.74 ms respectively; final batch working set was 88.37 MiB. A sustained run confirmed the global fixed-window limiter returned HTTP 429 after its 120/minute budget. These are loopback liveness metrics, not database capacity. Full data is in [BACKEND_PERFORMANCE_RESULTS.md](BACKEND_PERFORMANCE_RESULTS.md).

**AI/recovery:** 25 focused durable-AI polling/persistence and account-deletion lifecycle tests passed. They cover adaptive idle backoff, wake/shutdown, job durability/retry/cancellation behavior, deletion disablement, success idempotency, retryable failure, permanent block, and expired-lease recovery. Real Gemini/Stitch calls were not made.

**Blocked:** project/requirement/blueprint/profile/admin database latency, SQL plans, N+1 inspection under load, pool saturation, lock contention, database disconnect/timeout, and sustained AI worker throughput require a disposable native database and synthetic identities.

## Validation evidence

| Gate | Result |
| --- | --- |
| `dotnet restore Reqviora.sln` | passed |
| Debug build `--no-restore` | passed, 0 warnings, 0 errors |
| Release build `--no-restore` | passed, 0 warnings, 0 errors |
| `dotnet test Reqviora.sln --no-restore` | 501 passed, 0 failed, 19 explicit skips, 520 discovered |
| Offline contract executables | 236 passed, 0 failed |
| Focused privacy API | 3 passed, 0 failed |
| Focused deletion lifecycle | 5 passed, 0 failed |
| Focused AI/deletion recovery | 25 passed, 0 failed |
| PostgreSQL EF model drift | none |
| SQL Server EF model drift | none |
| `git diff --check` | passed |

The 19 skips are native/live checks requiring local PostgreSQL/SQL Server, Supabase bucket/database, SMTP/OCR/voice/AI providers, or ClamAV. They are not reported as passed. No final verification test failed. During TDD, expected compile failures proved the missing lifecycle, and an initial fixture run failed because required user FK rows were absent; the schema-faithful fixture was corrected before the green runs.

## Changed file groups

- Account deletion: domain entity, API controllers/receipt, processor/worker/executor, DI, DbContext, two provider migrations/snapshots, API and infrastructure tests.
- Repository/database/privacy docs: release strategy, migration verification, RLS report, ownership transfer, privacy and retention updates.
- Performance: reusable PowerShell load harness, baseline and results reports.
- Design/plan: `docs/superpowers/specs` and `docs/superpowers/plans` records.

## Human approvals and infrastructure still required

1. Independently review this branch/PR and require exact-head green CI before merge.
2. Configure and verify `main`/`develop` protection with `build-and-test`, `secret-scan`, and at least one independent approval.
3. Approve release version/window before any `main` synchronization or tag.
4. Supply authorized disposable PostgreSQL/SQL Server/Supabase infrastructure for native migrations, RLS/grants, two-user isolation, pooling, transaction, recovery, and load verification.
5. Obtain owner/legal approval for retention, legal holds, shared ownership transfer, notification, provider deletion, backups, and destructive account execution.
6. Keep real payment, deployment, external-provider expansion, production domains, and frontend work outside this scope.
