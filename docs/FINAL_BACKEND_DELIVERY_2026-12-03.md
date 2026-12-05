# REQVIORA backend delivery record — 2026-12-03

> Historical delivery record. For current-source evidence from 2026-12-05, use [BACKEND_FINAL_COMPLETION_REPORT.md](BACKEND_FINAL_COMPLETION_REPORT.md) and [BACKEND_TEST_REPORT.md](BACKEND_TEST_REPORT.md). Counts and readiness statements below apply only to the named historical commits.

## Scope completed in this delivery

- Fast-forwarded local `Varmitha` from `1077f06` to the already-integrated `develop` head `3b033dc`. PR #29 had no unique commits, and `Varmitha` had no commits that conflicted with `develop`.
- Preserved the layered API/Application/Domain/Infrastructure/PostgreSQL/SQL Server architecture.
- Enforced email OTP for every ordinary interactive login, including ordinary accounts that also enrolled TOTP. Administrator login continues to require administrator TOTP or recovery mechanisms and never falls back to email OTP.
- Replaced the stored reversible OTP value with a data-protected HMAC verifier, bound challenges to email/password/IP/device context, enforced five attempts, five-minute expiry, 60-second resend cooldown, resend invalidation, delivery-failure invalidation and atomic single-use consumption.
- Removed the fail-open `AuthService` constructor that silently disabled login security.
- Added secure browser endpoints: `POST /api/auth/browser/login`, `POST /api/auth/browser/refresh`, and `POST /api/auth/browser/logout`.
- Browser refresh credentials are returned only as `Secure; HttpOnly; SameSite=Lax; Path=/` `__Host-` cookies. Refresh and logout require a matching `X-CSRF-Token` double-submit value. Rotation replaces both cookies.
- Enabled credentialed CORS only for explicit configured origins; wildcard origins are not used.
- Added PostgreSQL and SQL Server migrations for challenge attempt tracking and the larger protected verifier payload.
- Updated V10 compatibility and frontend integration documentation.

## Compatibility and existing services

The reconciled branch already contains the V10 profile/avatar lifecycle, project and membership authorization, eight-step draft/builder persistence, Studio V10 round-trip state, Blueprint validation, approval/immutable revision, exports/Second Brain, MCP grants, durable AI jobs, document/voice pipelines, PayHere verification/refunds, V11 administration, health checks and business reference allocation. Those implementations were retained and regression-tested rather than duplicated.

Flutter/mobile clients keep using `POST /api/auth/login` and the existing `otpCode` retry behavior. Browser dashboards should use the new `/api/auth/browser/*` endpoints so JavaScript never receives a refresh token.

## Database changes

- PostgreSQL: `20261203042948_HardenMandatoryLoginOtp`.
- SQL Server: `20261203043008_HardenMandatoryLoginOtp`.
- Adds non-null `AccountActionTokens.AttemptCount` with default `0`.
- Expands `AccountActionTokens.TargetValue` from 320 to 1000 characters for the protected verifier envelope.
- Both EF model snapshots match the migrations; `has-pending-model-changes` passed for both providers.
- No database was reset and UUID primary/foreign keys were unchanged.

## Verification evidence

- Restore: passed.
- Debug build: passed, 0 warnings, 0 errors.
- Release build: passed, 0 warnings, 0 errors.
- xUnit: 382 passed, 0 failed, 4 skipped.
- Contract executables: 236 passed, 0 failed.
- Dependency audit: no vulnerable direct or transitive packages reported by configured NuGet sources.
- OpenAPI: generated as 3.0.4 with 161 paths; all three browser-session paths present.
- Health live: 200.
- Health ready with deliberately unavailable PostgreSQL: 503, as expected.
- Docker/container checks: not run because Docker is not installed on this workstation.
- Native PostgreSQL/SQL Server migration and concurrency tests: not run. No disposable PostgreSQL connection was configured; the running local SQL Server rejected the current Windows account. The four native tests were therefore reported as skipped, not passed.
- Live SMTP, Gemini, Stitch, OCR/transcription, private storage and PayHere calls: not run because approved credentials/infrastructure were not available.
- Gitleaks: not available locally; GitHub CI remains the authoritative history and working-tree secret scan.

## External and approval blockers

- Owner-approved legal policy wording is still required before policy publication can be called complete or compliant.
- Live Stitch generation cannot be certified without an officially supported, authorized integration. The adapter/capability boundary must continue to report unavailable rather than simulate success.
- Production credentials, HTTPS callback URLs, exact production origins, provider quotas and secret-manager configuration require owner/infrastructure input.
- A disposable native database environment and the full two-user/admin browser workflow are still required before release approval.
- Docker build/Compose validation and the remote GitHub Actions run must pass for the exact pushed commit.

## Local hosting

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__ReqvioraDatabase = '<development PostgreSQL connection>'
$env:Jwt__Key = '<at least 32 random characters>'
dotnet run --project src/Reqviora.Api --configuration Debug --urls http://0.0.0.0:5266
```

For LAN use, allow inbound TCP 5266 in Windows Firewall only on the intended private network profile. Browser cookie sessions require HTTPS; do not weaken `Secure` cookies for production.

## Readiness decision

- Development readiness: **8/10**. The local build, provider-independent tests, contracts and security regressions are green.
- Production readiness: **5/10**. Native database, Docker, live provider, legal-policy, full browser E2E and exact-commit CI evidence remain outstanding.
- Release decision: **NO-GO for production** until the blockers above are closed. The branch is suitable for continued V10/V11 development integration.

## Follow-up verification

- GitHub Actions run 47037179980 passed native database tests, the PostgreSQL backup/restore drill, contract suites, the container build, Compose validation and the secret scan for `c417504`.
- `0cbe012` added `GET /api/auth/browser/csrf` so an allowed dashboard origin can restore its session on a same-site HTTPS deployment. The V10 browser client still needs to adopt the browser endpoints.
- Gemini is available as an opt-in native completion transport. Local HTTP-double tests cover JSON mode, quota retries, blocked and incomplete output, and invalid configuration. Live provider acceptance remains outstanding.
- The complete V10-to-Blueprint mapping, dedicated OTP challenge contract, refresh-token family reuse handling, Stitch integration and backend policy/consent records remain open. See the integration guide for the browser contract that is implemented.
