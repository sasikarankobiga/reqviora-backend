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
