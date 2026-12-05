# Local backend setup guide

Verified on 2026-12-05 with .NET SDK 10.0.404 and PostgreSQL-compatible configuration. This guide covers the backend repository only.

## 1. Prerequisites

- .NET SDK version selected by `global.json` (10.0.404 at the verification commit).
- PostgreSQL 16+ or a Supabase PostgreSQL connection. SQL Server is also supported when `Database:Provider` is set to `SqlServer`.
- Optional: Docker Desktop for the checked-in local stack, Python/Poppler/Tesseract for the local OCR gateway, and ClamAV for antivirus acceptance.

Confirm the active SDK before restoring:

```powershell
dotnet --version
```

The value must satisfy `global.json`. Do not change the repository SDK pin merely to match an older workstation SDK.

## 2. Configure secrets outside Git

From the repository root:

```powershell
dotnet user-secrets set "ConnectionStrings:ReqvioraDatabase" "Host=localhost;Port=5432;Database=reqviora;Username=postgres;Password=<password>" --project src/Reqviora.Api
dotnet user-secrets set "Jwt:Key" "<random-secret-at-least-32-characters>" --project src/Reqviora.Api
```

For Supabase, use the session-pooler connection details from the project Connect panel and require TLS. For SQL Server, set `Database:Provider` to `SqlServer` and provide the corresponding ADO.NET connection string. See [DATABASE_CONFIGURATION.md](DATABASE_CONFIGURATION.md) for provider-specific examples and production rules.

Never commit database passwords, JWT keys, SMTP passwords, provider keys, Supabase service-role keys, PayHere secrets, or data-protection certificate passwords.

## 3. Restore, build, migrate, and run

```powershell
dotnet restore Reqviora.sln
dotnet tool restore
dotnet build Reqviora.sln -c Debug --no-restore
dotnet ef database update --project src/Reqviora.Infrastructure --startup-project src/Reqviora.Api
dotnet run --project src/Reqviora.Api
```

For a PostgreSQL database, also apply any required checked-in review SQL described in [DATABASE_MIGRATION_GUIDE.md](DATABASE_MIGRATION_GUIDE.md). Migration commands must target a disposable or explicitly approved database first. Do not run destructive migration commands against shared or production data without backup and approval.

Development endpoints:

- Swagger UI: `http://localhost:<port>/swagger`
- OpenAPI: `http://localhost:<port>/swagger/v1/swagger.json`
- Liveness: `http://localhost:<port>/health/live`
- Readiness: `http://localhost:<port>/health/ready`

Liveness confirms that the process is serving requests. Readiness also checks the configured database and required schema, so it must be unhealthy when the database is unreachable.

## 4. Run verification

```powershell
dotnet test Reqviora.sln -c Debug --no-restore
dotnet build Reqviora.sln -c Release --no-restore
dotnet list Reqviora.sln package --vulnerable --include-transitive
dotnet ef migrations has-pending-model-changes --project src/Reqviora.Infrastructure --startup-project src/Reqviora.Api -- --Database:Provider=PostgreSql
```

Some native database and live-provider tests are intentionally opt-in. Their environment variables, isolation requirements, and expected skips are recorded in [BACKEND_TEST_REPORT.md](BACKEND_TEST_REPORT.md). A skipped acceptance test is not a passing live-provider result.

## 5. Optional providers

All integrations are disabled or inert until explicitly configured:

- AI, Stitch and voice: see [AI_PROVIDER_CONFIGURATION.md](AI_PROVIDER_CONFIGURATION.md).
- OCR: see [OCR_CONFIGURATION.md](OCR_CONFIGURATION.md).
- SMTP: see [SMTP_CONFIGURATION.md](SMTP_CONFIGURATION.md).
- Private object storage, antivirus and database settings: see [DATABASE_CONFIGURATION.md](DATABASE_CONFIGURATION.md) and the production-readiness documentation.
- Billing and refunds remain disabled until merchant credentials, callback URLs, pricing, and business approval are complete.

In Development only, automated probes may set `Development:DisableBackgroundWorkers=true` to prevent AI and retention workers from polling while the HTTP surface is inspected. Do not use that diagnostic override as a production configuration.

## 6. Troubleshooting

- SDK resolution error: install the `global.json` SDK version or a permitted roll-forward patch.
- Startup says the connection string is missing: configure `ConnectionStrings:ReqvioraDatabase` through user secrets or environment variables.
- Startup says JWT configuration is invalid: provide a non-empty issuer/audience and a key of at least 32 characters; token lifetimes must remain within validated bounds.
- `/health/live` is 200 but `/health/ready` is 503: inspect database connectivity, TLS, credentials, migrations and review-schema checks.
- HTTP 429: the global unauthenticated/authenticated partition permits 120 requests per minute; authentication, invitations, AI and Stitch also have stricter policies.
- Provider tests skip: supply the documented opt-in variables only for disposable/test resources. Never point destructive native tests at a shared database.
