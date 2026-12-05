# Backend Remaining Workstreams Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Complete all safe, locally verifiable portions of backend workstreams 01, 02, 04, and 05 while preserving explicit infrastructure and approval gates.

**Architecture:** Extend the existing privacy request aggregate into a durable deletion state machine and isolate destructive behavior behind a disabled policy boundary. Add repository evidence documents and a loopback-safe performance harness; do not invent live database results.

**Tech Stack:** .NET 10, ASP.NET Core, EF Core, PostgreSQL, SQL Server, xUnit, PowerShell, GitHub Actions

**Spec:** `docs/superpowers/specs/2026-12-05-backend-remaining-workstreams-design.md`

## Global Constraints

- Backend repository only; no Flutter/Dart/frontend work.
- No deployment, production database change, real payment, or real provider cost.
- Never bypass branch protection, reviews, CI, or force-push.
- Account deletion execution stays disabled until owner/legal approval.
- Shared or production Supabase must not receive destructive or load tests.

## Review Focus

- A cancelled deletion must never be leased after an approval/cancellation race.
- A worker restart after a lease timeout must recover the same request without duplicate completion.
- Failure details persisted or returned to clients must be sanitized codes, not exception or secret text.
- Enabling the feature flag without an approved production executor must still delete nothing.
- Performance tooling must reject non-loopback targets unless the operator makes an explicit isolated-target choice.

---

### Task 1: Repository, release, database, and privacy evidence

**Files:**
- Create: `docs/RELEASE_STRATEGY.md`
- Create: `docs/DATABASE_MIGRATION_VERIFICATION.md`
- Create: `docs/RLS_ACCESS_CONTROL_REPORT.md`
- Create: `docs/PROJECT_OWNERSHIP_TRANSFER.md`
- Modify: `docs/DATA_RETENTION_POLICY.md`
- Modify: `docs/PRIVACY_POLICY_DRAFT.md`

**Interfaces:**
- Consumes: current GitHub refs/PR/CI evidence and migration source.
- Produces: explicit implemented/verified/blocked classifications and owner action checklists.

- [ ] Record exact branch, PR #68, CI, protection-permission, and release evidence.
- [ ] Document the eleven hardened tables, grant behavior, backend role implications, and unavailable live checks.
- [ ] Document ownership-transfer invariants and the missing owner/legal decisions without adding an endpoint.
- [ ] Verify all cross-links and ensure no unverified claim is marked complete.
- [ ] Commit focused evidence changes.

### Task 2: Durable account-deletion orchestration

**Files:**
- Modify: `src/Reqviora.Domain/Entities/PrivacyRequest.cs`
- Modify: `src/Reqviora.Infrastructure/Persistence/ReqvioraDbContext.cs`
- Create: `src/Reqviora.Infrastructure/Services/AccountDeletionExecution.cs`
- Create: `src/Reqviora.Infrastructure/Services/AccountDeletionWorker.cs`
- Modify: `src/Reqviora.Infrastructure/DependencyInjection.cs`
- Modify: `src/Reqviora.Api/Controllers/AdminPrivacyController.cs`
- Modify: `src/Reqviora.Api/Controllers/PrivacyController.cs`
- Modify: `src/Reqviora.Api/Features/Privacy/PrivacyReceipt.cs`
- Create/modify: PostgreSQL and SQL Server EF migrations and snapshots
- Test: `tests/Reqviora.Infrastructure.Tests/AccountDeletionLifecycleTests.cs`
- Test: `tests/Reqviora.Api.IntegrationTests/PrivacyEndpointsTests.cs`

**Interfaces:**
- Produces: `IAccountDeletionExecutor.ExecuteAsync(PrivacyRequest, CancellationToken)` and durable schedule/lease/result transitions.

- [ ] Write failing API tests for bounded waiting-period scheduling, status, and cancellation.
- [ ] Write failing persistence tests for disabled execution, lease recovery, success idempotency, retryable failure, and permanent policy block.
- [ ] Run the focused tests and confirm failures are caused by the missing lifecycle.
- [ ] Implement minimal state, coordinator, worker, policy-blocked production executor, DI registration, and API transitions.
- [ ] Generate migrations for both providers and verify no pending model changes.
- [ ] Run focused and full privacy/deletion tests; commit only after green evidence.

### Task 3: Reproducible performance and resilience harness

**Files:**
- Create: `tools/performance/Invoke-BackendLoad.ps1`
- Create: `docs/BACKEND_PERFORMANCE_BASELINE.md`
- Create: `docs/BACKEND_PERFORMANCE_RESULTS.md`
- Modify: `docs/BACKEND_PERFORMANCE_REPORT.md`

**Interfaces:**
- Produces: JSON measurements with concurrency, counts, elapsed time, RPS, p50/p95/p99, error rate, and optional CPU/memory deltas.

- [ ] Implement input validation and loopback safety before request generation.
- [ ] Run controlled 5/10/25/50-user liveness workloads against the local Release backend.
- [ ] Record actual results and distinguish process-only metrics from blocked database/AI/provider metrics.
- [ ] Exercise invalid target, timeout/error, and graceful stop paths.
- [ ] Commit harness and evidence.

### Task 4: Final verification and delivery

**Files:**
- Modify: `docs/BACKEND_FINAL_COMPLETION_REPORT.md`

**Interfaces:**
- Consumes: all prior task evidence.
- Produces: exact test counts, commits, blockers, and approval requirements.

- [ ] Run restore, Debug build, Release build, and full solution tests.
- [ ] Run PostgreSQL/SQL Server native suites when configured; otherwise record exact skips.
- [ ] Run contract executables, privacy/deletion focused tests, model-drift checks, and performance harness.
- [ ] Review the whole branch against this plan and fix Critical/Important findings with RED-to-GREEN tests.
- [ ] Commit, push, open a PR to `develop`, wait for exact-head CI, and never merge without required independent approval.
