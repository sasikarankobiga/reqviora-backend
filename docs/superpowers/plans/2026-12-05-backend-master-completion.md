# REQVIORA Backend Master Completion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Finish all independently achievable backend audit, defect closure, verification, documentation, and Git delivery work on `Kobiga` while preserving safety gates.

**Architecture:** Extend the existing Clean Architecture implementation only where current evidence proves a defect. Provider-independent verification runs locally; native databases and live providers remain opt-in, isolated acceptance paths. Documentation records exact commit-scoped evidence and separates passed, skipped, blocked, and approval-gated work.

**Tech Stack:** .NET SDK 10.0.404, ASP.NET Core, C# 14, EF Core 10, PostgreSQL/Npgsql, SQL Server, SQLite test fixtures, xUnit, Python/Tesseract OCR gateway, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-05-backend-master-completion-design.md`

## Global Constraints

- Backend repository only: `https://github.com/sasikarankobiga/reqviora-backend.git`.
- Work on `Kobiga`, based on the latest remote commit; do not force-push or bypass protection.
- No frontend inspection or changes, no deployment, and no production infrastructure changes.
- Keep real payment disabled and do not configure PayHere credentials.
- Do not apply destructive migrations or account deletion; preserve existing data.
- Use tests first for every production-code feature, defect fix, refactor, or behavior change.
- Never print, store, or commit credentials.

## Review Focus

- Cross-user and cross-project access must return no private data; owning-user behavior remains intact.
- Missing provider credentials or unavailable scanners must fail closed with bounded, non-sensitive errors.
- Concurrent/replayed authentication, invitation, export, AI-job, and privacy operations must remain idempotent and ownership-scoped.
- Migration/model verification must not connect to or mutate the existing Supabase database.
- Payment-disabled and deletion-disabled configurations must preserve free project use while preventing irreversible actions.

---

### Task 1: Establish current commit and automated baseline

**Files:**
- Modify: `docs/BACKEND_TEST_REPORT.md`
- Modify: `docs/BACKEND_FINAL_COMPLETION_REPORT.md`

**Interfaces:**
- Consumes: `Reqviora.sln`, `global.json`, `.config/dotnet-tools.json`, remote refs.
- Produces: exact restore/build/test counts, skipped-test reasons, SDK and commit evidence.

- [ ] **Step 1: Run restore and Debug build with SDK 10.0.404**

Run: `dotnet restore Reqviora.sln` then `dotnet build Reqviora.sln -c Debug --no-restore`

Expected: both exit 0; build reports 0 warnings and 0 errors.

- [ ] **Step 2: Run the exact solution suite and retain machine-readable results**

Run: `dotnet test Reqviora.sln --no-build --no-restore --logger trx`

Expected: 0 failed; every skip is named with its environmental precondition.

- [ ] **Step 3: Run Release build**

Run: `dotnet build Reqviora.sln -c Release --no-restore`

Expected: exit 0 with 0 warnings and 0 errors.

- [ ] **Step 4: Record exact counts and environment**

Update the test/final reports with commit SHA, SDK/runtime, passed/failed/skipped counts, and commands. Do not copy stale counts.

- [ ] **Step 5: Commit the verified baseline reports with the final documentation batch**

### Task 2: Complete architecture, API, database, and security audit

**Files:**
- Create: `docs/BACKEND_COMPLETE_AUDIT.md`
- Create: `docs/DATABASE_CONFIGURATION.md`
- Create: `docs/DATABASE_MIGRATION_GUIDE.md`
- Create: `docs/SECURITY_AUDIT.md`
- Create: `docs/BACKEND_API_REFERENCE.md`

**Interfaces:**
- Consumes: controllers, DI registrations, EF contexts/configurations/migrations, middleware, workers, tests, configuration validators.
- Produces: evidence matrix of implemented, partial, external-blocked, approval-gated, and defective behavior.

- [ ] **Step 1: Audit unresolved markers, routes, authorization, DI, options, health checks, workers, and provider adapters**

Expected: every actionable critical/high finding names a file and a reproducing test; intentional null/result paths are not mislabeled.

- [ ] **Step 2: Validate EF migrations without applying them**

Run both provider `dotnet ef migrations has-pending-model-changes` commands using the repository manifest.

Expected: no pending model changes for PostgreSQL and SQL Server, or a precisely diagnosed snapshot mismatch.

- [ ] **Step 3: Audit package vulnerabilities and tracked-secret patterns**

Run: `dotnet list Reqviora.sln package --vulnerable --include-transitive`

Expected: no known vulnerable package, or an evidence-backed remediation task. Secret scanning must not print matched secret values.

- [ ] **Step 4: Write the five audit/configuration/reference documents**

Expected: documents match current source, contain no frontend implementation tasks, and distinguish local evidence from live external acceptance.

### Task 3: Fix reproduced backend defects using TDD

**Files:**
- Test: owning project under `tests/Reqviora.Application.Tests`, `tests/Reqviora.Infrastructure.Tests`, or `tests/Reqviora.Api.IntegrationTests`
- Modify: only the production file responsible for each reproduced defect
- Modify: matching PostgreSQL and SQL Server migrations/snapshots only if the tested defect requires a schema change

**Interfaces:**
- Consumes: findings from Task 2.
- Produces: minimal backward-compatible fixes with regression tests.

- [ ] **Step 1: Write one failing behavior test per confirmed defect**

Expected: the test fails for the audited defect, not for setup or a typo.

- [ ] **Step 2: Run the focused test and capture RED evidence**

Expected: the assertion fails with the expected actual behavior.

- [ ] **Step 3: Implement the smallest correction**

Preserve public DTOs, routes, database data, provider boundaries, payment-disabled behavior, and deletion approval hold.

- [ ] **Step 4: Run focused and full suites**

Expected: focused test passes and the entire relevant suite has 0 failures.

- [ ] **Step 5: Commit each independent fix**

Use a specific `fix(...)` or `test(...)` message and stage only owning files.

### Task 4: Verify privacy and destructive-operation gates

**Files:**
- Modify: `docs/PRIVACY_POLICY_DRAFT.md`
- Modify: `docs/DATA_RETENTION_POLICY.md`
- Modify: `docs/BACKEND_COMPLETE_AUDIT.md`
- Test: `tests/Reqviora.Api.IntegrationTests/PrivacyEndpointsTests.cs` only if a missing invariant is found

**Interfaces:**
- Consumes: `PrivacyController`, `AdminPrivacyController`, `PersonalExport`, `PrivacyRetention`, `PrivacyRequest`.
- Produces: tested export coverage and an explicit owner/legal approval gate for destructive deletion.

- [ ] **Step 1: Verify export ownership, encryption, expiry, and excluded secrets**

Run the focused privacy integration tests.

Expected: another user receives no data; hashes/tokens are absent; expired packages are cleared without deleting account data.

- [ ] **Step 2: Verify deletion request lifecycle**

Expected: password confirmation, explicit phrase, idempotent active slot, administrator authorization/MFA policy, self-approval denial, revision concurrency, cancellation, and `ExecutionEnabled=false` remain enforced.

- [ ] **Step 3: Document the destructive gate**

State that waiting-period length, retention categories, shared-project ownership transfer, legal-record retention, and final deletion execution require owner/legal approval. Do not add an executable deletion worker before those decisions.

### Task 5: Verify providers, OCR, workers, and payment-disabled operation

**Files:**
- Create: `docs/AI_PROVIDER_CONFIGURATION.md`
- Create: `docs/OCR_CONFIGURATION.md`
- Create: `docs/SMTP_CONFIGURATION.md`
- Modify: `docs/BACKEND_TEST_REPORT.md`

**Interfaces:**
- Consumes: provider adapter tests, `services/ocr-gateway`, protected acceptance workflows, configuration-presence checks.
- Produces: exact provider status: live-passed, adapter-passed, unavailable, or missing-credential blocked.

- [ ] **Step 1: Detect credentials and local dependencies without printing values**

Expected: report only configured/missing names, Tesseract language availability, Docker/ClamAV availability, and isolated test-database presence.

- [ ] **Step 2: Run all offline provider, job, payment-disabled, document, OCR-contract, export, and admin tests**

Expected: 0 failures; do not promote doubles to live acceptance.

- [ ] **Step 3: Run locally available live/smoke acceptance**

Run only against authorized isolated endpoints and disposable data. For unavailable dependencies, record the exact blocker and continue.

- [ ] **Step 4: Document secure configuration and failure behavior**

Include timeouts, retries, response limits, TLS expectations, private storage, antivirus fail-closed behavior, and credential handling without secrets.

### Task 6: Run contract, local runtime, and performance acceptance

**Files:**
- Create: `docs/LOCAL_SETUP_GUIDE.md`
- Create: `docs/BACKEND_PERFORMANCE_REPORT.md`
- Modify: `docs/BACKEND_TEST_REPORT.md`

**Interfaces:**
- Consumes: all test projects, offline console contract projects, local API configuration, health endpoints.
- Produces: current endpoint-contract counts, health/runtime evidence, and reproducible local measurements.

- [ ] **Step 1: Run every test/contract project outside the solution individually**

Expected: every project is either passed with count/evidence or explicitly skipped with its missing isolated dependency.

- [ ] **Step 2: Start the API with non-secret local test configuration**

Expected: process starts, Swagger/OpenAPI responds, liveness is 200, readiness accurately reflects the configured database, and shutdown is graceful.

- [ ] **Step 3: Run a documented local performance workload**

Capture request count, concurrency, warm-up, average latency, P95, throughput, errors, process peak working set, and CPU time. Label hardware/configuration and do not claim production capacity.

- [ ] **Step 4: Write setup, test, and performance reports**

Expected: commands are reproducible and measurements are actual outputs from this commit.

### Task 7: Reconcile final documentation

**Files:**
- Modify: `README.md`
- Create: `docs/BACKEND_FINAL_COMPLETION_REPORT.md`
- Modify/create all documents required by the master brief

**Interfaces:**
- Consumes: Tasks 1-6 evidence.
- Produces: one coherent backend handoff with no stale readiness claims.

- [ ] **Step 1: Cross-check every master acceptance item**

Classify each as verified, external-blocked, approval-gated, or not applicable; cite the evidence command/test/file.

- [ ] **Step 2: Remove or supersede contradictory readiness claims**

Do not rewrite historical evidence as if it happened on the current commit; point readers to the current final report.

- [ ] **Step 3: Review documentation for secrets and frontend work**

Expected: no credentials and no frontend implementation task; frontend is mentioned only as an excluded boundary where necessary.

### Task 8: Final verification, commit, push, and CI

**Files:**
- Verify: all changed backend files

**Interfaces:**
- Consumes: completed working tree and full evidence.
- Produces: clean commits on `Kobiga`, pushed remote SHA, PR/CI links where repository permissions and workflow state allow.

- [ ] **Step 1: Run full clean verification**

Run restore, Debug/Release builds, exact solution tests, contract executables, EF model checks, vulnerability audit, whitespace check, and secret scan.

Expected: 0 unreported failures; external skips are named.

- [ ] **Step 2: Review diff and changed-file scope**

Expected: only backend repository files; no generated secrets, test results, local databases, artifacts, or unrelated changes.

- [ ] **Step 3: Commit remaining coherent documentation and verification changes**

Use meaningful messages; record all commit SHAs.

- [ ] **Step 4: Push `Kobiga` without force**

Run: `git push origin Kobiga`

Expected: remote `Kobiga` equals local HEAD.

- [ ] **Step 5: Verify PR and CI for the exact pushed SHA**

Report links and conclusions only when the exact SHA is visible. Do not merge unless required checks and approvals pass and the repository workflow requires it.
