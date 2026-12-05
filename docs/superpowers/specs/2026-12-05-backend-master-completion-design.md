# REQVIORA Backend Master Completion Design

## Intent

Complete and verify the backend on `Kobiga` without frontend work, production deployment, real-payment enablement, destructive production database operations, or unsupported readiness claims. The result must be locally runnable, regression-tested, documented from current evidence, and safe to hand to CI and the repository owner.

## Verified current state

- `origin/Kobiga` and `origin/develop` both point to `c58c91d6fe4aafba8fbd5bd76b770a18aa22d7f0`; `origin/main` is 289 commits behind.
- The repository pins .NET SDK `10.0.404`. That SDK is installed in an isolated per-user tools directory and restore succeeds without changing `global.json`.
- Debug build succeeds with zero warnings and errors.
- The solution xUnit suites pass locally. Tests that require disposable native databases are skipped when their explicit connection settings are absent.
- Authentication, secure browser sessions, project access, invitations, eight guided-builder steps, Blueprint workflows, durable AI jobs, document/voice adapters, private storage, export, billing safeguards, administration, privacy export, and deletion request/approval hold already exist.
- Destructive account deletion is intentionally not executable: receipts report `ExecutionEnabled=false`, and approved requests stop in `approved_hold`.

## Goals

- Re-audit current source, persistence, migrations, configuration, API contracts, security, workers, providers, tests, and documentation.
- Close only defects reproduced on the current source, using a failing test before each production-code change.
- Run provider-independent and locally available acceptance checks, and distinguish mocked/adapter verification from live verification.
- Produce the requested backend-only audit, setup, configuration, security, privacy, API, test, performance, and final completion reports.
- Commit and push reviewed backend changes to `Kobiga`, then verify the exact remote commit and available CI evidence.

## Non-goals and approval gates

- Do not inspect, build, test, or modify any frontend repository or frontend source.
- Do not deploy any application or configure production infrastructure.
- Keep billing enforcement, checkout, notifications, and refunds disabled; do not configure PayHere credentials.
- Do not apply migrations to the existing Supabase database or run destructive database operations.
- Do not execute account deletion. Owner-approved retention/deletion policy, legal review, explicit feature enablement, and an authorized disposable environment are required first.
- Do not claim live Gemini, Stitch, voice, SMTP, Supabase, ClamAV, OCR, database, backup, or CI success without direct evidence for the exact commit.

## Approaches considered

### Selected: evidence-driven gap closure on the existing architecture

Retain the layered API/Application/Domain/Infrastructure design and the existing provider boundaries. Establish current baselines, audit for concrete gaps, add regression tests for reproduced defects, make the smallest compatible fixes, and update documentation with measured results. This minimizes regression risk and preserves the already substantial backend.

### Rejected: broad rewrite by checklist

Re-implementing modules named in the master prompt would duplicate working code, risk route/schema incompatibility, and erase prior security work without evidence of a defect.

### Rejected: enable destructive or live-provider workflows to force acceptance

Turning on payments, deletion, or external providers without approved credentials and policy would violate the task's safety boundaries and would not produce trustworthy acceptance evidence.

## Architecture and verification

- Treat controllers as the public contract, application services as use-case boundaries, domain entities as lifecycle authorities, and Infrastructure as the provider/persistence boundary.
- Use SQLite-backed integration tests for deterministic local authorization and workflow coverage, plus opt-in native PostgreSQL/SQL Server tests only with disposable connection strings.
- Validate both EF provider snapshots without applying migrations.
- Exercise offline contract executables individually because several are intentionally outside `Reqviora.sln`.
- Exercise the self-hosted OCR gateway only when its local Tesseract dependencies are present; otherwise record the exact missing dependency and retain adapter tests.
- Gather performance numbers with a documented local workload and environment; never generalize local measurements into production capacity.
- Treat GitHub Actions as authoritative only after the exact pushed commit completes.

## Security and data handling

- Never print or commit secret values. Credential checks report presence/absence only.
- Preserve generic authentication failures, mandatory email verification/login challenge, refresh rotation, session revocation, admin MFA, ownership checks, rate limits, secure headers, bounded provider responses, private storage, and fail-closed antivirus/provider behavior.
- Preserve user/project/payment/audit data. Migrations are inspected and model-checked but not applied to the configured Supabase database.
- Privacy export coverage must exclude password hashes, refresh/action tokens, provider credentials, and other users' private data.

## Completion standard

The branch is complete for independently achievable local work when all available builds/tests/checks pass, documented measurements are reproducible, current critical/high findings are fixed or approval-gated, required documents reflect exact evidence, the working tree is secret-reviewed, commits are pushed without force, and CI status for the pushed commit is reported accurately.
