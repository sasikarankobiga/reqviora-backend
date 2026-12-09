# Production deployment checklist

1. Require green GitHub Actions for build, regression, contracts, Gitleaks, native PostgreSQL/SQL Server, backup/restore, Docker build, and Compose validation.
2. Apply provider-specific migrations in isolated staging first; verify backup and restore before production.
3. Inject JWT, database, SMTP, storage, PayHere, and Data Protection secrets through the deployment secret store only.
4. Keep billing disabled until PayHere sandbox callback, duplicate notification, refund, and reconciliation tests pass.
5. Run browser E2E against an isolated frontend/backend staging environment.
6. Obtain explicit release and production deployment approval. Do not test against shared Supabase or production data.

## Compose configuration and acceptance

The checked-in Compose template now passes through `RATELIMITING__MODE`, `RATELIMITING__AIREQUESTSPERMINUTE`, `RATELIMITING__STITCHREQUESTSPERMINUTE`, `STORAGE__PROVIDER`, `STORAGE__SUPABASEURL`, `STORAGE__SUPABASEBUCKET`, `STORAGE__SUPABASESERVICEKEY`, `STORAGE__SIGNEDURLSECONDS` and `STORAGE__CLAMAVPORT` to the API. Defaults remain Local rate limiting, Local storage and mandatory antivirus. Use Database rate limiting only after the matching migration, with a shared primary database and identical limits across instances. Supabase requires a pre-created private isolated bucket, authorized server-only credentials and verified HTTPS; the template does not create a bucket. Configure trusted proxy settings through an approved deployment override if required, not by accepting arbitrary forwarded headers. The bundled ClamAV listens on 3310; change that setting only with a corresponding approved service configuration.

CI validates default and synthetic override settings without printing the rendered environment. This does not prove connectivity, secret validity, shared-instance deployment behavior or real storage/antivirus acceptance. Do not render production Compose secrets into CI logs. Use the separate authorized staging procedure in [billing and storage rollout](BILLING_STORAGE_RELEASE_CLOSURE.md) and [privacy and shared rate limits](PRIVACY_CENTER_AND_AI_USAGE_API.md).

## Antivirus adapter acceptance

The scanner now requires a complete bounded null-terminated ClamAV reply before classifying an upload as clean. Partial, malformed and oversized replies fail closed. Regression tests cover fragmented replies, invalid success-like text and connection failure. The CI isolated ClamAV test runs the same production .NET adapter against a disposable loopback-only daemon, verifying a synthetic clean upload and the harmless standard EICAR test fixture. It does not connect to customer storage or deployed scanners. A green CI is evidence for the isolated fixture only; staging still requires the configured scanner, private storage and actual deployment acceptance.

## Isolated SMTP and OTP acceptance

CI now includes an opt-in API integration test that uses the production SMTP transport against a disposable loopback receiver with mandatory STARTTLS and process-local certificate trust. The reserved synthetic recipient receives the registration link and six-digit OTP; the test consumes the verification link and verifies that the login challenge cannot be replayed. The fixture never relays mail, never uses external credentials, and removes temporary message files. This checks TLS transport and the API flow with an isolated SQLite database; it is not evidence of authentication at a real SMTP provider, real mailbox delivery, spam filtering or production account behavior. The authorized external SMTP acceptance workflow and inbox confirmation remain release gates.

## Multi-process shared request-budget acceptance

The isolated PostgreSQL HTTPS CI acceptance now starts two separate real Kestrel API processes on loopback ports 5266 and 5267 using the same freshly migrated disposable database, development-only certificate and database rate-limiting configuration. In a fresh database-clock minute, 16 concurrent malformed synthetic login-challenge requests alternate between the two processes. Exactly 10 must reach model validation (HTTP 400) and 6 must be rejected by the shared authentication policy (HTTP 429 with valid Retry-After). Both liveness endpoints must still return 200. No real account is created, no OTP or provider request is sent, and no demo or production deployment is contacted. This is a small cross-process acceptance check, not a throughput benchmark, production load certification, proxy test or multi-region test. Actual staging and rollback approval remain release gates.

## Production environment wiring — 09 December 2026

The root Compose template and `.env.example` now expose SMTP timeout/retry, AI timeout, AIJobs polling/lease/retry/size limits, invitation expiration, and privacy waiting/execution settings. Defaults match the existing application configuration. The environment example also documents the scanner retry settings and optional private OCR overlay inputs. Keep `PRIVACY__DELETIONEXECUTIONENABLED=false`; hosted startup validation rejects enabling destructive execution. Keep optional providers disabled until approved and configured. These changes do not supply real credentials or establish provider connectivity.

The root Compose template still provisions its own local PostgreSQL service. It must not be mistaken for the existing hosted Supabase database configuration. A separate approved deployment configuration must use the intended database identity and verified TLS, with reviewed migration history and backup evidence. Set actual frontend HTTPS origins, account-link URL, certificate files, trusted proxies (if applicable), and secrets for the selected hosting environment. Do not commit secrets, private keys, or populated environment files. The selected production topology, real secret provisioning, deployment, and runtime acceptance remain pending. No build, tests, live migration, or deployment were performed for this update.
