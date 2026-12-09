# DOC-01 — Backend technical architecture

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Purpose and scope
REQVIORA is a requirements-to-design workflow platform. The backend captures project intent, converts typed, document and voice input into reviewable requirements, supports a guided design workflow, validates a Blueprint, freezes an approved revision and creates controlled exports. AI suggestions are not accepted decisions until human review. The Flutter Web client consumes an ASP.NET Core REST API; the backend owns authorization, validation and persistence. This is a modular application with external service adapters, not a claim of independently deployed microservices.

## Technology and module boundaries
| Module | Responsibility |
| --- | --- |
| Reqviora.Api | ASP.NET Core HTTP host, controllers, authentication, authorization, rate limits, health and error handling |
| Reqviora.Application | Use cases, DTOs, contracts, validation and provider interfaces |
| Reqviora.Domain | Business entities, invariants and domain concepts |
| Reqviora.Infrastructure | EF Core/Npgsql persistence, repositories/services, storage, SMTP, AI, jobs, security adapters |
| Reqviora.SqlServer.Persistence | Alternate SQL Server context and provider-specific migrations |
| Reqviora.Review.Persistence | Requirement review persistence and related database access |
| services/ocr-gateway | Private Python/Tesseract/Poppler OCR service, packaged as a container |
| contracts, tests, tools | Blueprint/input contracts, automated verification and local operational tools |

The repository pins .NET SDK 10.0.404 in global.json with latestMajor roll-forward. PostgreSQL is the default data provider; the SQL Server provider is a supported alternative, not the active database. Supabase is the user's reported hosted PostgreSQL and private object store. No production hosting has been selected or authorized.

## Logical architecture
```mermaid
flowchart TD
    F[Flutter Web client] -->|HTTPS REST, bearer| A[ASP.NET Core API]
    A --> B[Application contracts and validation]
    B --> C[Domain model]
    B --> I[Infrastructure services and workers]
    I --> D[(PostgreSQL / Supabase)]
    I -. alternative .-> S[(SQL Server)]
    I --> O[Private object storage]
    I --> P[Gemini / voice / Stitch adapters]
    I --> T[SMTP / OCR / ClamAV]
    I --> M[Scoped MCP handoff]
```
The diagram represents logical dependencies and runtime data flows, not a verified live deployment topology. Controllers call application and infrastructure contracts; EF persists relational state. External calls remain behind adapter and feature-configuration boundaries.

## End-to-end business flow
1. Register, verify email, authenticate and establish a scoped session. Create a project or accept an authorized invitation.
2. Capture ideas and source documents/voice; validate input size and media type; scan uploaded files when scanner is required. Preserve source evidence and reviewable transcripts.
3. Extract requirement candidates through configured adapters, or add manual candidates. Review, edit, accept, reject, defer or clarify; use optimistic revisions to prevent stale decisions.
4. Persist the eight guided builder steps: identity/audience, features/screens, navigation, theme/brand, components/layout, interactions/states, AI design workspace and review/preview.
5. Generate/map a canonical Blueprint, validate schema and graph references, then explicitly approve the exact current revision. Studio state is not itself approval authority.
6. Generate a bounded export from the approved revision. Restrict access to authorized project members and owner-specific operations. Preserve historical immutable revisions; MCP, if authorized, reads approved handoff data through scoped grants.

## Cross-cutting design
Authentication is JWT-based with server-side session validation; browser refresh credentials use protected cookies and CSRF proof. The backend applies role and project membership checks independently of Flutter UI. Durable AI jobs use leases, retry limits, idempotency and persisted outcomes. Private files use an abstraction over local storage and Supabase. Audit/correlation records are separated from user-facing error messages. The deletion lifecycle is guarded and disabled in production; see DOC-06.

## Operational boundaries
Use `/health/live` for process liveness and `/health/ready` for database/review-schema readiness. A healthy process is not proof that all external services work. The frontend and backend releases must be pinned and aligned; historic CI does not certify a new release pair. Development and production configuration differ, and public Development hosting is not a supported workaround for production validation. Second Brain decisions, testing and hosting remain on hold.

## Evidence and references

- [README.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/README.md)
- [global.json](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/global.json)
- [docs/DATA_FLOW.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/DATA_FLOW.md)
- [docs/BACKEND_API_REFERENCE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/BACKEND_API_REFERENCE.md)
- [docs/V10_BACKEND_HANDOVER.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/V10_BACKEND_HANDOVER.md)
- [docs/AI_PROVIDER_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/AI_PROVIDER_CONFIGURATION.md)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
