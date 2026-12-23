# Local backend setup guide

Updated: 2026-12-22. This guide covers the current connected .NET 10 backend
and its isolated local development listener. It does not authorize schema
changes to a shared or production database.

## 1. Prerequisites

- The .NET SDK selected by `global.json`.
- PostgreSQL 16+ or an approved Supabase PostgreSQL project. SQL Server is also
  supported when `Database:Provider` is set to `SqlServer`.
- Git and PowerShell on Windows.
- A trusted ASP.NET Core localhost HTTPS development certificate.
- A separately trusted PEM certificate and private key for the Flutter Web
  development server, containing `DNS:localhost`.

Confirm the active SDK before restoring:

```powershell
dotnet --version
```

The value must satisfy `global.json`. Do not change the repository SDK pin
merely to match an older workstation SDK.

Trust the ASP.NET Core development certificate once:

```powershell
dotnet dev-certs https --trust
```

Never commit certificates or private keys. The Flutter web certificate paths
are supplied through local environment variables and are not stored in Git.

## 2. Configure secrets outside Git

From the repository root, configure the database connection and JWT signing key
using .NET user-secrets. Use the connection for the explicitly approved
development database:

```powershell
dotnet user-secrets set "ConnectionStrings:ReqvioraDatabase" "<approved PostgreSQL connection string>" --project src/Reqviora.Api
dotnet user-secrets set "Jwt:Key" "<random secret of at least 32 characters>" --project src/Reqviora.Api
```

For Supabase, use the shared **Session Pooler** connection details from the
project's Connect panel. The setup script accepts the Dashboard's PostgreSQL
URI (`postgresql://...`) and converts it locally to Npgsql's
`Host=...;Port=...;Database=...;Username=...;Password=...` format. It also
accepts an Npgsql keyword/value connection string directly. The shared Session
Pooler uses port 5432; do not use the transaction pooler (port 6543) for this
persistent backend. Password characters reserved by URI syntax must be
percent-encoded in the copied URI. The secret is stored in .NET User Secrets;
the raw value is not printed. For SQL Server, set `Database:Provider` to
`SqlServer` and provide the corresponding ADO.NET connection string. See
[DATABASE_CONFIGURATION.md](DATABASE_CONFIGURATION.md) for provider-specific
examples and production rules.

Never commit database passwords, JWT keys, SMTP passwords, provider keys,
Supabase service-role keys, PayHere secrets, or data-protection certificate
passwords. Do not paste them into issues, chat messages, or screenshots.

## 3. Restore, build and run without changing the database schema

The normal run process must not apply migrations. From the backend repository
root:

```powershell
dotnet restore Reqviora.sln
dotnet build Reqviora.sln -c Debug --no-restore
$env:Cors__AllowedOrigins__0 = 'https://localhost:3011'
$env:AccountLinks__BaseUrl = 'https://localhost:3011'
dotnet run --project src/Reqviora.Api --no-launch-profile --urls https://localhost:5266
```

The checked-in Windows launcher `RUN_BACKEND_WINDOWS.bat` applies the same
isolated local origins and starts the API at `https://localhost:5266`.
The connected Flutter Web origin is `https://localhost:3011`.

Keep the protected demo ports 3001 and 5265, their databases, accounts,
projects and exports untouched. Do not change the API URL to the protected
demo origin to work around a local configuration error.

### Database schema changes are a separate operation

Do not run `dotnet ef database update` as part of ordinary startup. Before any
migration against a shared database:

1. Identify the target Supabase project and database using non-secret metadata.
2. Verify a restorable backup or approved recovery point.
3. Compare the repository migration list with the live
   `public."__EFMigrationsHistory"`.
4. Review the generated SQL and the independent
   `database/reqviora_review` scripts.
5. Apply only the approved, missing changes using the documented migration
   procedure, then verify schema parity and readiness.

A local API startup must never silently modify a shared database. See
[DATABASE_MIGRATION_GUIDE.md](DATABASE_MIGRATION_GUIDE.md) for the controlled
migration procedure.

Development endpoints:

- Swagger UI: `https://localhost:5266/swagger`
- OpenAPI: `https://localhost:5266/swagger/v1/swagger.json`
- Liveness: `https://localhost:5266/health/live`
- Readiness: `https://localhost:5266/health/ready`

Liveness confirms that the process is serving requests. Readiness also checks
the configured database and required schema. Require HTTP 200 from both
endpoints before frontend acceptance; do not bypass a readiness failure.

## 4. Run verification

```powershell
dotnet test Reqviora.sln -c Debug --no-restore
dotnet build Reqviora.sln -c Release --no-restore
dotnet list Reqviora.sln package --vulnerable --include-transitive
dotnet ef migrations has-pending-model-changes --project src/Reqviora.Infrastructure --startup-project src/Reqviora.Api -- --Database:Provider=PostgreSql
```

Some native database and live-provider tests are intentionally opt-in. Their
environment variables, isolation requirements, and expected skips are recorded
in [BACKEND_TEST_REPORT.md](BACKEND_TEST_REPORT.md). A skipped acceptance test
is not a passing live-provider result.

## 5. Optional providers

All integrations are disabled or inert until explicitly configured:

- AI, Stitch and voice: see [AI_PROVIDER_CONFIGURATION.md](AI_PROVIDER_CONFIGURATION.md).
- OCR: see [OCR_CONFIGURATION.md](OCR_CONFIGURATION.md).
- SMTP: see [SMTP_CONFIGURATION.md](SMTP_CONFIGURATION.md).
- Private object storage, antivirus and database settings: see
  [DATABASE_CONFIGURATION.md](DATABASE_CONFIGURATION.md) and the
  production-readiness documentation.
- Billing and refunds remain disabled until merchant credentials, callback
  URLs, pricing, and business approval are complete.

In Development only, automated probes may set
`Development:DisableBackgroundWorkers=true` to prevent AI and retention workers
from polling while the HTTP surface is inspected. Do not use that diagnostic
override as a production configuration.

## 6. Troubleshooting

- SDK resolution error: install the SDK selected by `global.json`.
- Startup says the connection string is missing: configure
  `ConnectionStrings:ReqvioraDatabase` through user-secrets or environment
  variables.
- Startup says JWT configuration is invalid: provide a non-empty
  issuer/audience and a key of at least 32 characters; token lifetimes must
  remain within validated bounds.
- `/health/live` is 200 but `/health/ready` is 503: inspect database
  connectivity, TLS, credentials, EF migrations and review-schema checks.
- HTTP 429: respect the server retry interval; do not create an unbounded retry
  loop.
- Provider tests skip: supply the documented opt-in variables only for
  disposable/test resources. Never point destructive native tests at a shared
  database.
