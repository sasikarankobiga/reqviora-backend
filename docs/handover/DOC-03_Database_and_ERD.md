# DOC-03 — Database model and ER diagram

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Storage model
EF Core 10 maps the backend relational model. PostgreSQL/Npgsql is default; SQL Server has an alternate persistence context and native rowversion support for drafts. The user's active database is hosted Supabase PostgreSQL. Private `reqviora_review` stores review requirements, events and clarifications; it is separate from direct client-table access. The following model inventory is from the remote ReqvioraDbContext DbSet declarations (not a live schema dump).

| Domain | Entity sets |
| --- | --- |
| Identity and security | Users, Roles, RefreshTokens, AccountActionTokens, LoginAudits, AuditEvents, RateLimitBuckets |
| Workspace/collaboration | Workspaces, WorkspaceMembers, Projects, ProjectMembers, ProjectInvitations |
| Input | Requirements, ProjectDocuments, ProjectDocumentSegments, VoiceTranscripts, VoiceTranscriptSegments |
| Design and approvals | Blueprints, Components, Features, Screens, NavigationRoutes, Approvals, ProjectDrafts, DesignDraftVersions |
| Version graph | DraftRequirements, RequirementSourceEvidence, DraftFeatures, DraftFeatureRequirements, DraftScreens, DraftScreenFeatures, ScreenActions, NavigationEdges |
| Validation/export | ValidationRuns, ValidationFindings, ValidationTelemetry, ApprovedRevisions, ExportRecords, ExportJobDiagnostics |
| AI/MCP | AiJobs, AiUsageAttempts, McpAccessGrants |
| Billing | ProjectPaymentOrders, PaymentRefundRequests, ProjectPricing, PaymentOrders, PaymentTransactions, ProjectEntitlements, PaymentRefunds, PaymentAuditRecords |
| Privacy/retention | PrivacyRequests, AccountDeletionCheckpoints, AccountDeletionOwnershipTransfers, StorageOrphanObservations, StorageOrphanEvents |
| Admin operations | PlatformSettingRevisions, SupportIncidents, SupportIncidentHistory |

Names represent DbSet properties; physical naming, exact columns, keys and constraints must be read from the EF model and migrations. Additional local December 9 entities (work items, legal hold events, tombstone marker and related changes) are reported, not present in this inspected baseline.

## Logical ERD — core project and revision workflow
```mermaid
erDiagram
 USER ||--o{ WORKSPACE : owns
 USER ||--o{ PROJECT : owns
 WORKSPACE o|--o{ PROJECT : contains
 USER ||--o{ PROJECT_MEMBER : participates
 PROJECT ||--o{ PROJECT_MEMBER : grants
 PROJECT ||--o| PROJECT_DRAFT : resumes
 PROJECT_DRAFT ||--o{ DESIGN_DRAFT_VERSION : records
 APPROVED_REVISION o|--o{ DESIGN_DRAFT_VERSION : seeds
 DESIGN_DRAFT_VERSION ||--o{ DRAFT_REQUIREMENT : includes
 DRAFT_REQUIREMENT ||--o{ REQUIREMENT_SOURCE_EVIDENCE : cites
 DESIGN_DRAFT_VERSION ||--o{ DRAFT_FEATURE : includes
 DRAFT_FEATURE ||--o{ DRAFT_FEATURE_REQUIREMENT : maps
 DRAFT_REQUIREMENT ||--o{ DRAFT_FEATURE_REQUIREMENT : traces
 DESIGN_DRAFT_VERSION ||--o{ DRAFT_SCREEN : includes
 DRAFT_SCREEN ||--o{ DRAFT_SCREEN_FEATURE : maps
 DRAFT_FEATURE ||--o{ DRAFT_SCREEN_FEATURE : appears_on
 DRAFT_SCREEN ||--o{ SCREEN_ACTION : owns
 SCREEN_ACTION ||--o{ NAVIGATION_EDGE : triggers
 DRAFT_SCREEN ||--o{ NAVIGATION_EDGE : connects
 DESIGN_DRAFT_VERSION ||--o{ VALIDATION_RUN : validates
 VALIDATION_RUN ||--o{ VALIDATION_FINDING : reports
 DESIGN_DRAFT_VERSION ||--o| APPROVED_REVISION : freezes
 VALIDATION_RUN ||--o| APPROVED_REVISION : authorizes
 APPROVED_REVISION ||--o{ APPROVAL : audits
 APPROVED_REVISION ||--o{ EXPORT_RECORD : packages
```
The ERD follows the repository persistence design. Membership is unique per project/user, a project may have no workspace, the draft is stable per project, and each save creates a version with new concurrency token. Composite keys bind links within the same version. The approval transaction freezes the validated version and records approval. An approved fork starts a new draft without rewriting history.

## Additional relationships and deletion risks
Document segments and voice segments follow their parent cascade; refresh and account-action tokens follow the user FK in the baseline. LoginAudit user FK may be set null. AI jobs bind to projects and users; voice transcripts have project/reviewer links; MCP grants reference project, approved revision and owner. Ownership transfer rows reference the privacy request, project, current owner and recipient. Financial, support and immutable revision references can prevent physical deletion. This is why local privacy changes use a minimal disabled tombstone and guarded ordering instead of blindly cascading a user deletion.

## Database security and configuration
Use a private backend database identity. PostgreSQL migrations enable RLS and revoke direct grants from PUBLIC and applicable Supabase client roles for server-owned tables. RLS/grants must be verified with the deployed roles; source DDL is not proof of current live settings. Do not expose `reqviora_review` to Data API. Obtain direct or session-pooler details from the Supabase Connect panel; do not use transaction pooler for migrations or transaction-sensitive work. Prefer TLS VerifyFull with approved CA and explicit host validation in the target environment. Keep SQL parameter logging and detailed errors disabled.

## Migration control (do not execute now)
| Provider | Migration project/context |
| --- | --- |
| PostgreSQL | src/Reqviora.Infrastructure; ReqvioraDbContext |
| SQL Server | src/Reqviora.SqlServer.Persistence; SqlServerReqvioraDbContext |
| Review schema | database/reqviora_review/001_create_review_store and 002_create_clarifications provider-specific SQL |

The remote baseline includes `20261208132208_AddAccountDeletionPreparation` (PostgreSQL) and `20261208132238_AddAccountDeletionPreparation` (SQL Server). The December 9 initial report lists AddGuardedAccountDeletion (20261208221844 and 20261208221914). Later summaries list HardenAccountDeletionIdentity (20261208223658 and 20261208223704), AllowGuardedPersonalDraftPurge (20261208224500 and 20261208224501), and additional Phase 07/final migration work whose exact identifiers are unavailable. These are not a complete inventory of the local tree. The preparation migration was not reported applied to hosted DB; compare all IDs to __EFMigrationsHistory rather than using the largest timestamp or historical counts. Existing live schema and grants were not inspected for this documentation.

When authorized: preserve and review the exact source; compare both model snapshots; generate and inspect idempotent SQL offline; use disposable native databases first; review locks, cascade and trigger behavior, permission changes and downgrade guards; confirm backup and rollback; then obtain explicit hosted application approval. Do not apply migrations now. A schema mismatch can affect ordinary API queries, even while deletion remains disabled.

## Evidence and references

- [src/Reqviora.Infrastructure/Persistence/ReqvioraDbContext.cs](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/src/Reqviora.Infrastructure/Persistence/ReqvioraDbContext.cs)
- [docs/database/rashmina-persistence.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/database/rashmina-persistence.md)
- [docs/DATABASE_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/DATABASE_CONFIGURATION.md)
- [docs/DATABASE_MIGRATION_GUIDE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/DATABASE_MIGRATION_GUIDE.md)
- [docs/ACCOUNT_DELETION_IMPLEMENTATION_2026-12-08.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/ACCOUNT_DELETION_IMPLEMENTATION_2026-12-08.md)
- [docs/RLS_ACCESS_CONTROL_REPORT.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/RLS_ACCESS_CONTROL_REPORT.md)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
