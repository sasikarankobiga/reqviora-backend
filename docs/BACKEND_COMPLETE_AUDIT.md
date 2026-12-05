# Backend complete audit

Audit date: 2026-12-05 (Asia/Colombo)
Audited baseline: `c58c91d6fe4aafba8fbd5bd76b770a18aa22d7f0`
Branches at audit start: `origin/Kobiga` = `origin/develop` = baseline; `origin/main` was 289 commits behind.

## Scope and method

This audit covers only `reqviora-backend`: 55 controller files with 220 attributed HTTP actions, 38 domain entity files, 54 Infrastructure service files, 28 PostgreSQL migrations, 25 SQL Server migrations, background workers, configuration, middleware, provider adapters, and automated tests. No frontend source or production environment was inspected or changed.

Evidence used:

- Full source and configuration searches for unfinished markers, route/authorization declarations, DI registrations, exception paths, persistence configuration, migrations, workers, provider boundaries, and tests.
- Restore plus zero-warning Debug and Release builds on .NET SDK 10.0.404.
- 515 discovered solution tests: 496 passed, 0 failed, 19 opt-in native/provider tests skipped.
- EF `has-pending-model-changes` for PostgreSQL and SQL Server: both report no changes since the latest migration; no database was contacted or mutated.
- NuGet direct/transitive vulnerability audit: no known vulnerable package from configured sources.
- Local high-confidence tracked-secret pattern scan: no match; tracked appsettings contain no non-empty credential fields. Gitleaks is not installed locally, so CI history scanning remains required.

## Architecture assessment

| Area | Evidence and status |
| --- | --- |
| Domain | Entity and lifecycle types cover identity, sessions, projects, membership, invitations, drafts/revisions, requirements, validation, AI jobs/usage, documents/voice, exports, billing/refunds, privacy, administration, incidents, settings, storage review, and audit. No unfinished marker found. |
| Application | Interfaces and services isolate authentication, projects, review, builder/Blueprint mapping, providers, billing, exports, validation, sharing, administration, and health. Tests exercise core use cases. |
| Infrastructure | EF Core contexts, provider-specific migrations, repositories, security, storage, SMTP, AI/OCR/voice/Stitch/PayHere adapters, job worker, retention worker, and health checks are registered centrally. |
| API | Fallback authorization requires authentication. Anonymous actions are explicit for registration/login/challenges, recovery/verification, admin MFA bootstrap/recovery, PayHere notification, root, and health. Project APIs use owner/member/editor checks. |
| Persistence | PostgreSQL is the default provider; SQL Server remains supported. Both snapshots match their migrations. PostgreSQL RLS hardening revokes direct `PUBLIC`, `anon`, `authenticated`, and `service_role` table grants for remaining private tables. |
| Background work | Persistent AI jobs implement leases, retries, timeouts, cancellation, shutdown, usage recording, and adaptive idle polling. Retention removes only explicitly expired credentials/export packages unless an approved cleanup switch is enabled. |
| Errors/observability | Central Problem Details responses, correlation IDs, request audit events, bounded logging, readiness/liveness checks, and provider-specific error codes exist. Unexpected exceptions are not returned to callers. |

## Business-module status

| Module | Status | Current evidence / remaining boundary |
| --- | --- | --- |
| Authentication and sessions | Implemented and locally verified | Registration, mandatory verification, login OTP/TOTP, challenge expiry/resend/attempt limits, refresh rotation, browser CSRF/cookies, logout, revocation, password/email change, recovery, MFA, login history, disabled-account/session-version checks. Live SMTP is external-blocked. |
| Users | Implemented and locally verified | Profile read/edit, private profile image lifecycle, security and session controls. Live private storage is external-blocked. |
| Projects/collaboration | Implemented and locally verified | CRUD, ownership, membership, invitations, drafts, versions, overview, quotas, project-scoped authorization. Native concurrent invitation acceptance is skipped without a disposable database. |
| Requirements | Implemented and locally verified | Extraction orchestration, candidates, evidence, reviews, clarifications, manual requirements, persistence. Live AI completion is external-blocked. |
| Guided builder | Implemented and locally verified | All eight typed step endpoints persist/validate through the draft/Blueprint workflow. |
| Blueprint/design | Implemented and locally verified | Generation/regeneration contracts, validation runs/findings, versions, approval, approved revisions, retrieval, Studio projection, Stitch candidate/import boundary. Live provider acceptance is separate. |
| Documents/OCR/voice | Implemented; provider acceptance partial | Upload bounds, media validation, threat scanning, PDF/DOCX/text parsing, OCR adapter, voice adapter, evidence segments, private storage and deletion. Tesseract gateway includes English/Tamil/PDF/image support; local dependency acceptance is reported separately. |
| Export | Implemented and locally verified | Authorized creation, persistence, status, download, diagnostics, expiry/cleanup boundaries. |
| Administration | Implemented and locally verified | Overview, users/roles/projects, audit, AI jobs/usage, billing, privacy holds, storage review, incidents, health, settings, validation, profile/security. Administrator policy requires role plus MFA claim. |
| Billing | Implemented but intentionally disabled | Signed/idempotent PayHere lifecycle and refund boundaries exist. Enforcement, checkout, notifications, and refunds remain off; free project operation is preserved. No live payment was attempted. |
| Privacy export | Implemented and locally verified | Reauthentication, ownership, encrypted package, expiry, audits, selected profile/project/membership/billing/security/AI data, exclusion of hashes/tokens/other users. |
| Account deletion | Approval-gated by design | Request, reauthentication, explicit confirmation, active-slot idempotency, administrator MFA authorization, self-approval denial, optimistic revision, approval hold, cancellation, and audit exist. Execution is deliberately unavailable (`ExecutionEnabled=false`). Owner/legal decisions are still required for waiting period, retention, shared-project transfer, and destructive processing. |

## Security assessment

Verified controls include ASP.NET password hashing; mandatory email verification; rate limiting; OTP attempt, expiry, cooldown and replay controls; JWT signature/issuer/audience/lifetime checks; 30-second clock skew; refresh rotation/revocation; session fingerprint and per-request database session checks; admin MFA; explicit CORS origins in production; secure browser cookies and CSRF proof; HSTS/HTTPS redirection outside Development; no-store API responses; `nosniff`; generic Problem Details; bounded provider responses; disabled redirects/cookies/loggers for sensitive provider transports; parameterized EF/ADO.NET access; storage path validation; antivirus fail-closed production validation; secret redaction; and private storage signed URLs.

No critical or high source defect was reproduced on the audited commit. The following are release limitations, not local passes:

- Gitleaks history scan and exact-commit CI must run remotely because Gitleaks is unavailable locally.
- Native PostgreSQL/Supabase TLS, RLS, privilege, migration, concurrency, backup/restore, and advisor checks require an authorized disposable environment.
- Global EF automatic retries are intentionally not enabled. Many workflows use explicit transactions; enabling a retrying execution strategy without wrapping whole idempotent transactions would be unsafe. Connection recovery is currently health detection, bounded commands, provider pooling, transaction/idempotency logic, and 503 handling. A broader retry design requires a separate transaction-by-transaction review.
- The API adds HSTS, HTTPS redirect, no-store, and `nosniff`; ingress should also enforce host allowlisting and any organization-standard response headers. This is operational hardening, not a reproduced authorization bypass.

## Database findings

- PostgreSQL and SQL Server snapshots are current. Migration order is timestamped and monotonic per provider.
- PostgreSQL has three provider-only migrations beyond SQL Server: its initial schema differs, and `20261204130000_HardenRemainingPrivateTables` is PostgreSQL-specific RLS/grant hardening. This is expected rather than a missing SQL Server migration.
- The application requires a connection string at startup and never commits one. Npgsql pooling is enabled by default, but pool size, timeout, TLS verification, and Supabase connection mode remain deployment connection-string decisions.
- Never use a transaction-mode pooler for migration tooling. Use the direct Supabase connection for migrations/backup/restore and an approved persistent-backend direct or session-pooler connection for the API.

## Conclusion

The current backend is a substantial, coherent implementation with green provider-independent regression evidence and no reproduced critical/high defect. It is locally development-ready once a database/JWT/local-storage configuration is supplied. It is not production-certified until the external/native/provider/legal/CI gates in the final report are completed.
