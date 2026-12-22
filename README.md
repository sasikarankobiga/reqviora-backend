# REQVIORA Backend

Clean Architecture foundation for the REQVIORA API, targeting .NET 10 and PostgreSQL.

Current backend evidence: [completion audit](docs/BACKEND_COMPLETE_AUDIT.md) · [API reference](docs/BACKEND_API_REFERENCE.md) · [test report](docs/BACKEND_TEST_REPORT.md) · [security audit](docs/SECURITY_AUDIT.md) · [local setup](docs/LOCAL_SETUP_GUIDE.md) · [final completion report](docs/BACKEND_FINAL_COMPLETION_REPORT.md).

## Projects

- `Reqviora.Domain` — entities and domain building blocks
- `Reqviora.Application` — use cases, DTOs, and interfaces
- `Reqviora.Infrastructure` — persistence and external service adapters
- `Reqviora.Api` — ASP.NET Core HTTP API

## Run locally

### Prerequisites

- .NET SDK selected by `global.json` (10.0.404 at the current verification commit)
- PostgreSQL 16+, or Docker Desktop with Docker Compose

### Option 1: Docker Compose

Create a local `.env` from `.env.example`, replace the example password, then run:

```bash
docker compose up --build
```

The API is available at `http://localhost:8080`. The `.env` file is ignored by Git.

### Option 2: .NET CLI

Keep credentials outside tracked configuration. From the repository root:

```bash
dotnet user-secrets set "ConnectionStrings:ReqvioraDatabase" "Host=localhost;Port=5432;Database=reqviora;Username=postgres;Password=<your-password>" --project src/Reqviora.Api
dotnet user-secrets set "Jwt:Key" "<a-random-secret-with-at-least-32-characters>" --project src/Reqviora.Api
dotnet restore
dotnet tool restore
dotnet build
dotnet dev-certs https --trust
$env:Cors__AllowedOrigins__0 = 'https://localhost:3011'
$env:AccountLinks__BaseUrl = 'https://localhost:3011'
dotnet run --project src/Reqviora.Api --no-launch-profile --urls https://localhost:5266
```

You can alternatively set `ConnectionStrings__ReqvioraDatabase` as an environment variable.

For a hosted Supabase database, copy the session-pooler connection details from
the project's **Connect** panel, add `SSL Mode=Require`, and save the resulting
Npgsql connection string in the same user-secret key. Do not commit the database
password. The connected local Flutter origin is
`https://localhost:3011`, and the isolated API listens at
`https://localhost:5266`. The older demo ports 3001 and 5265 are reserved
and must not be used by the current local development launcher.

## Development endpoints

- Swagger UI: `GET /swagger`
- OpenAPI JSON: `GET /swagger/v1/swagger.json`
- Liveness: `GET /health/live`
- Database readiness: `GET /health/ready`

Swagger is enabled only in the Development environment. The readiness endpoint reports unhealthy until PostgreSQL is reachable.

## Configuration

| Key | Required | Purpose |
| --- | --- | --- |
| `ConnectionStrings:ReqvioraDatabase` | Yes | PostgreSQL connection string |
| `Cors:AllowedOrigins` | For browser clients | Explicit frontend origins |
| `Jwt:Issuer` | Day 2 | Access-token issuer |
| `Jwt:Audience` | Day 2 | Access-token audience |
| `Jwt:Key` | Yes | Signing key supplied through secrets/environment |
| `Jwt:AccessTokenMinutes` | No | Access-token lifetime; defaults to 15 minutes |
| `Jwt:RefreshTokenDays` | No | Refresh-token lifetime; defaults to 7 days |
| `AccountLinks:BaseUrl` | Email workflows | HTTPS frontend base URL used in verification/reset links |
| `Database:Provider` | No | `PostgreSql` (default) or `SqlServer` |
| `Smtp:*` | Production email | SMTP host, port, TLS, sender, and secret-backed credentials |
| `AI:Enabled` | No | Defaults to `false`; enable only after G0-07 provider approval |
| `AI:*` | After provider approval | OpenAI-compatible endpoint, model, and secret-backed API key |
| `Storage:*` | Documents/exports | Private root, limits, retention, and ClamAV connection |
| `Security:AdminEmails` | Admin MFA | Accounts blocked from password login until MFA is enrolled, then always challenged |
| `Invitations:ExpirationHours` | No | Project invitation lifetime; defaults to 72 hours (1–720) |
| `Billing:Enabled` | No | Defaults to `false`; enable only after merchant approval and price approval |
| `Billing:MerchantId` / `Billing:MerchantSecret` | When billing is enabled | PayHere checkout credentials supplied through the secret store |
| `Billing:DefaultProjectPriceUsdMinor` | When billing is enabled | Approved USD price in integer cents; project-specific prices may be set by an administrator |
| `Billing:ReturnUrl` / `CancelUrl` / `NotifyUrl` | When billing is enabled | HTTPS browser and server callback URLs; only the signed notify callback changes payment state |
| `Billing:RefundsEnabled` / `AppId` / `AppSecret` | Optional | Separate PayHere Merchant API configuration for administrator refunds |

No passwords, connection credentials, or JWT signing keys should be committed.

See [production readiness](docs/production-readiness.md) for secret management, MFA provisioning, antivirus, monitoring, backup, restore, and release checks.

## Build

```bash
dotnet restore
dotnet tool restore
dotnet build
dotnet test
```

## Database migrations

After configuring the connection string, apply the checked-in schema with:

```bash
dotnet tool restore
dotnet ef database update --project src/Reqviora.Infrastructure --startup-project src/Reqviora.Api
```

[Draft and approval persistence ERD, SQL Server setup, and integration tests](docs/database/rashmina-persistence.md)

## Current implementation status

The backend contains the API host, Application/Domain/Infrastructure layers, PostgreSQL and SQL Server EF providers, authentication and MFA, owner/member authorization, projects and requirements, privacy/export workflows, documents and OCR adapters, AI/voice orchestration, Blueprint generation/validation, billing gates, administration, audit, retention and health checks. Optional network providers and real payments remain disabled until their credentials and business approvals are supplied.

The 2026-12-05 completion run found and test-first fixed a personal-data export coverage gap. Local builds, xUnit suites, contract executables, provider-independent checks, model snapshots and HTTP runtime probes are recorded in [BACKEND_TEST_REPORT.md](docs/BACKEND_TEST_REPORT.md). Live providers, native disposable databases and production deployment are not claimed.

### Authentication endpoints

- `POST /api/auth/register`
- `POST /api/auth/login`
- `POST /api/auth/refresh`
- `POST /api/auth/logout`
- `GET /api/users/me` (Bearer token required)
- `POST /api/account-security/email-verification/request` (Bearer token required)
- `POST /api/account-security/email-verification/confirm`
- `POST /api/account-security/password/forgot`
- `POST /api/account-security/password/reset`
- `POST /api/account-security/email-change/request` (Bearer token required)
- `POST /api/account-security/email-change/confirm`

Refresh tokens are returned only when issued or rotated. The database stores their SHA-256 hashes, not the raw token values. Logout is idempotent and revokes an active refresh token.
Email verification, password reset, and email-change tokens are random, stored only as SHA-256 hashes, expire after 30 minutes, and are single-use. Password reset and confirmed email change revoke active refresh-token sessions. Authentication endpoints have a stricter per-IP rate limit than the global API limit.

### Project endpoints

- `POST /api/projects` - create a project for the authenticated user
- `GET /api/projects` - list projects owned by or shared with the authenticated user
- `GET /api/projects/{id}` - read an owned or shared project
- `PUT /api/projects/{id}` - update all nine project fields (owner only)
- `GET /api/projects/{id}/members` - list the owner and project members
- `PUT /api/projects/{id}/members/{userId}` - update an accepted `Viewer` or `Editor` (owner only)
- `DELETE /api/projects/{id}/members/{userId}` - remove a member (owner only)
- `POST/GET /api/projects/{id}/invitations` - create/list secure invitations (owner only)
- `POST /api/projects/{id}/invitations/{invitationId}/revoke` - revoke a pending invitation
- `POST /api/projects/{id}/invitations/{invitationId}/resend` - invalidate and replace its token
- `POST /api/project-invitations/accept` - accept as the verified recipient
- `POST /api/project-invitations/reject` - reject as the verified recipient

All project endpoints require `Authorization: Bearer <access-token>`. Viewers can read shared project content; Editors can also save drafts, validate, review requirements, upload documents, and invoke input intelligence. Approval, export creation, project metadata updates, and member administration remain owner-only. A ready-to-run request collection is available at `docs/api/projects.http`.

First-time membership requires accepted email-bound invitations. Raw tokens are emailed and are never returned by list APIs or stored in plaintext. See [secure project invitations](docs/project-invitations.md).

### Requirement review

`POST /api/projects/{projectId}/requirements/{requirementId}/review` accepts a
Bearer token from the project owner. Send the decision and its expected
revision in an `application/json` request body.

```json
{"expectedRevision": 1, "decision": "accept"}
```

Supported decisions are `accept`, `edit`, `reject`, and `defer`. An `edit`
requires `editedTitle` and `editedDescription` and returns the requirement to
`suggested` until it is explicitly accepted. The API records the reviewer from
the authenticated token and returns the requirement ID, status, and new
revision. A stale revision or invalid status transition returns HTTP 409.

The review endpoint uses the existing `ConnectionStrings:ReqvioraDatabase`.
In development, apply the EF migrations above and the matching review schema:
`database/reqviora_review/001_create_review_store.sql` for PostgreSQL or
`database/reqviora_review/001_create_review_store.sqlserver.sql` for SQL Server.
Then apply `database/reqviora_review/002_create_clarifications.sql` (PostgreSQL)
or `database/reqviora_review/002_create_clarifications.sqlserver.sql` (SQL Server).
The PostgreSQL scripts handle absent `anon` and `authenticated` roles.
Use the private backend database connection; do not expose `reqviora_review`
through the Supabase Data API. See [database deployment checks](docs/database/core-workflow-deployment.md).
`/health/ready` also probes the review tables and expected columns without writing data.

## Blueprint and input-pipeline coverage

| Tasks | Implementation and verification |
| --- | --- |
| 1–3 | Blueprint v1 validation covers all six ID types, duplicate IDs, and broken references. [Schema](contracts/schemas/blueprint/blueprint.v1.schema.json) · [Semantic validator](src/Reqviora.Application/Features/UIGeneration/Blueprint/Validation/BlueprintContractValidator.cs) · [Schema tests](tests/Reqviora.Blueprint.SchemaTests/Program.cs) · [Graph tests](tests/Reqviora.Blueprint.ContractTests/Program.cs) |
| 4–7 | Input Studio covers text, documents, voice, and manual input. The input pipeline suite covers provider contracts, document parsing, source evidence mapping, and editable Tamil and English transcripts. [AI provider contract](src/Reqviora.Application/Features/AIOrchestration/ProviderContracts.cs) |
| 8–9 | Structured extraction limits candidates to known source evidence. Human review supports accept, edit, reject, defer, and clarification. The review API records decisions with revision checks and audit history. |
| 10–11 | The draft generator builds feature and screen graphs from confirmed requirements using the component registry. Regeneration validates provider output against Blueprint v1 and the graph validator, preserves confirmations and protected edits, and returns the current draft on invalid output or provider failure. |

The provider-independent V1 contracts support a configurable OpenAI-compatible gateway for
structured candidates and Tamil/English transcription. Provider execution is disabled by
default (`AI__Enabled=false`) while G0-07 approval remains pending, and AI output never bypasses
human confirmation. Text extraction and voice transcription require explicit consent before any
provider call. MCP is separately feature-gated (`Mcp__Enabled=false` by default)
and limited to authenticated, owner-scoped read-only tools, resources, and prompts.
Blueprint schema, input pipeline, generation, and review checks run in .NET 10 CI.

## Windows Quick Start

### Prerequisites

- Git
- .NET SDK compatible with global.json
- Authorized PostgreSQL database access
- Trusted local HTTPS development certificates

### Clone and configure

    git clone https://github.com/sasikarankobiga/reqviora-backend.git
    cd reqviora-backend
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\\SETUP_BACKEND_WINDOWS.ps1

The setup script preserves existing local user-secrets. It does not print their
values. Configure SMTP and AI credentials only through the documented local
secret-store process when those providers are approved.

Trust the local ASP.NET Core development certificate once:

    dotnet dev-certs https --trust

### Start the isolated backend

    .\\RUN_BACKEND_WINDOWS.bat

API URL: `https://localhost:5266`

Frontend origin: `https://localhost:3011`

The launcher sets the matching Development CORS and account-link origins and
does not apply EF or review-schema migrations. The protected demo ports 3001 and
5265 remain reserved. Use the current frontend run guide for the trusted
localhost certificate required by Flutter Web.

### Verify backend health

    curl.exe -i https://localhost:5266/health/live
    curl.exe -i https://localhost:5266/health/ready

Both endpoints should return HTTP 200. A readiness failure must be investigated
before running the frontend; do not bypass database or review-schema checks.

Never commit actual credentials or user secrets. Database migrations require an
explicitly approved target and a verified backup.
OCR live verification and production ClamAV activation remain deferred.
Mandatory file security validation remains enabled.
Payment remains disabled until merchant approval and sandbox acceptance.
Production hosting remains on hold.
