# Security audit

Audit baseline: `c58c91d6fe4aafba8fbd5bd76b770a18aa22d7f0` on 2026-12-05.

## Verified controls

- Passwords use ASP.NET Identity hashing; credentials are never returned.
- Email verification is mandatory before login. Ordinary login uses a protected, context-bound, single-use email OTP with expiry, resend cooldown, invalidation, and attempt limits. Administrators use TOTP/recovery and never fall back to email OTP.
- JWTs validate issuer, audience, signature, lifetime, and session fingerprint with 30 seconds of clock skew. Authenticated requests recheck user disabled/session state and optional refresh-session state.
- Refresh tokens are random, stored by hash, rotated, revoked on logout/session management, and scoped during replay handling. Browser refresh credentials use `Secure`, `HttpOnly`, `SameSite=Lax`, `__Host-` cookies and double-submit CSRF proof.
- Authorization has an authenticated fallback policy. Administrator routes require an admin role plus the administrator-MFA claim. Project endpoints enforce owner/member/editor policies, and integration tests cover cross-user/project denial.
- Global and named rate limits cover anonymous/authentication/invitation/AI/Stitch requests. Database mode is fail-closed with 503 when its shared limiter is unavailable.
- EF LINQ and parameterized ADO.NET commands prevent string-concatenated SQL injection in reviewed paths. DTO annotations and explicit bounds limit request fields/files/provider responses.
- API responses are `no-store`, use `nosniff`, return correlation IDs, and hide internal exception/provider/database details. Non-Development uses HSTS and HTTPS redirection.
- Production requires explicit HTTPS CORS origins, trusted proxy addresses when forwarded headers are enabled, persistent encrypted Data Protection keys, TLS SMTP, antivirus, and approved provider settings.
- Sensitive provider clients disable redirects and cookies; OpenAI-compatible voice/OCR clients remove request loggers; API-key/authorization headers are redacted where factory logging remains.
- Local and Supabase storage validate object paths, bound streams, require private authenticated routes/signed URLs, and support fail-closed antivirus policy.
- PostgreSQL private tables receive RLS/grant hardening. No service key or connection string is committed.

## Verification evidence

- Debug/Release: 0 warnings, 0 errors.
- Solution tests: 496 passed, 0 failed, 19 explicitly skipped native/live checks.
- NuGet vulnerability audit: no known vulnerable direct/transitive package from configured sources.
- High-confidence tracked-secret pattern scan: no match; tracked appsettings contain no non-empty credential fields.
- Gitleaks is unavailable locally. GitHub Actions must scan the exact pushed commit and reachable history.

## Open release gates

| Gate | Status |
| --- | --- |
| Native PostgreSQL/Supabase RLS, grants, two-user isolation and migrations | Blocked without an authorized disposable database |
| Real SMTP, Gemini, Stitch, voice, OCR, private storage, ClamAV | Opt-in live acceptance; results reported separately |
| Destructive account deletion | Disabled pending owner/legal retention and transfer policy |
| Real payment | Intentionally disabled and out of acceptance scope |
| Gitleaks/history and exact-commit CI | Pending pushed commit |
| Backup/restore | No claim; requires an isolated authorized restore target |

## Findings

No critical/high source vulnerability was reproduced in the local audit. Operational hardening still requires ingress host allowlisting, environment-standard headers/monitoring, secret-manager configuration, protected Data Protection keys, exact CORS/proxy settings, native-database validation, and CI secret scanning. These controls must be verified in the target environment; source configuration alone is not proof.

## Completion follow-up — 2026-12-05

The status above records the original local audit baseline. Subsequent completion evidence supersedes the pending CI/native-database/backup items where noted:

- PR #71 head `b08c1cdf96fef0a50a5076da49a6fb57203dafdd` passed GitHub Actions run [#301](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47491505899) (including `build-and-test` and `secret-scan`) before merge to `develop` at `8e374e721f39e40e0e2158e7856f6684ef0814d0`. CI exercised disposable PostgreSQL and SQL Server migration/security checks, backup/restore, HTTPS acceptance, and synthetic OCR/SMTP/ClamAV acceptance. This is not a live Supabase tenant, third-party provider, or production recovery test.
- The local solution rerun on this completion line passed 506 tests with 20 explicit environment/native skips; 236 offline contract checks passed. No known vulnerable NuGet package was reported. See [BACKEND_TEST_REPORT.md](BACKEND_TEST_REPORT.md) and [BACKEND_FINAL_COMPLETION_REPORT.md](BACKEND_FINAL_COMPLETION_REPORT.md).
- Account-deletion execution remains intentionally fail-closed. No approved legal-hold/retention or shared-ownership transfer policy exists, so destructive execution remains disabled.
- The requested current-release DUMMY PAYMENT MODE is **not implemented**: billing code still creates PayHere-provider checkout orders and default configuration disables billing. Do not enable PayHere as a substitute. A separate, explicitly non-financial dummy checkout contract and its entitlement semantics require product confirmation before implementation; this is a release-scope gap, not a live payment acceptance claim.
- PRs #70 and #71 were merged without submitted independent reviews recorded by GitHub. Green CI is not a substitute for the requested review/approval gate.

Remaining live-provider credentials, production ingress/secret configuration, legal approvals, and independent code review remain external release gates.
