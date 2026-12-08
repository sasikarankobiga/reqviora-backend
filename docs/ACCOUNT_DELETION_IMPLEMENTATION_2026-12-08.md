# Privacy and account deletion implementation

Date: 2026-12-08. Baseline: latest `develop`. Working branch: `Kobiga`.

## Implemented safely

- New deletion approvals use the approved 14-day waiting-period default. Existing `ExecuteAfterUnix` values are not migrated or rewritten.
- Current-password confirmation, explicit deletion phrase, independent administrator approval and administrator MFA policy are preserved.
- Readiness inspection checks account identity, owned/shared projects, accepted transfer plans and unresolved legal-hold, billing, provider and object-deletion policy gates.
- Shared-project transfer proposals require an existing verified active viewer or editor and explicit revision-safe recipient acceptance. A proposal records intent only. The project owner and collaborators keep their existing access.
- Durable idempotent checkpoint and transfer-plan tables are supplied for PostgreSQL and SQL Server. No migration was applied to a hosted database.
- A guarded refresh-token/session/MCP revocation component requires a valid execution lease and passing preflight. Local credential updates and its checkpoint commit together. The registered executor never calls it.
- Request, scheduled, rejected and cancelled emails use the existing email service after a successful database commit. Failure/completion notification hooks exist for the guarded lifecycle. Delivery is best-effort with existing SMTP retries. Durable redelivery and post-anonymization completion delivery are deferred.
- The worker retains leases, bounded retries and recovery, now with a final preflight before leasing. A failed preflight records a sanitized terminal reason and audit event.
- Hosted configuration validation rejects `Privacy:DeletionExecutionEnabled=true`. The registered executor remains `PolicyBlockedAccountDeletionExecutor` and reports unavailable.

## Explicitly deferred or blocked

- Per-table deletion/anonymization for `Users`, authentication history, audits, support, settings, billing and project data.
- Per-object deletion rules for profile images, documents, voice/audio and generated/exported AI artifacts.
- Legal-hold source, authority, release and appeal rules.
- Billing/tax/fraud/chargeback retention categories and durations.
- Provider deletion guarantees, retry contracts and evidence; backup expiry/restore propagation.
- Shared workspace ownership, outstanding charges/consents, administrator reversal and transfer dispute rules.
- Final anonymized identity format and immutable completion-record content.

Readiness fails closed until actual legal-hold, provider and per-object checks are implemented. No configuration flag clears these blockers.

## Cleanup and retention decision register

| Scope | Required decision before implementation |
| --- | --- |
| `Users`, `RefreshTokens`, `AccountActionTokens`, `LoginAudits` | Decide whether an FK-backed user record must remain, which identity/contact/credential fields to clear, whether identifiers may be linked across records, and when to expire login and action-token history. |
| `Projects`, `Workspaces`, members, invitations, requirements and drafts | Approve personal versus shared classification, workspace and billing rights, proposed-owner eligibility, and old-owner membership. Keep shared content and immutable approved revisions intact. Decide how author attribution within revision snapshots must be handled. |
| `ProjectDocuments`, segments, profile images, `VoiceTranscripts`, audio/segments and exported ZIPs | Define provenance and surviving references before removal. Confirm shared, derived and versioned objects are preserved and specify object keys, deletion evidence and recovery rules for Local and Supabase storage. |
| `AiJobs`, generated blueprints/designs, `AiUsageAttempts` | Separate personal prompt/result data from shared project output and usage records. Approve unlinking/redaction rules and deletion evidence for Gemini, Stitch, the configured AI/voice adapter and the OCR gateway. |
| Billing tables, audit events, privacy requests/checkpoints/transfers, support and operational telemetry | Approve exactly which fields, linkable identifiers, records and durations are necessary for tax, fraud, disputes, accountability and support. Define the final completion record and retention policy. |
| Provider and backup copies | Confirm deletion APIs or operator procedures, dependencies and retry guarantees. Approve SMTP retention, storage/provider backup windows, restore-time reapplication and verification of expiry. |
| Legal holds | Identify the authoritative system and approving role. Define hold scope, review, release and behavior when that system cannot be reached. |

## Migration and release safety

`AddAccountDeletionPreparation` creates `AccountDeletionCheckpoints` and `AccountDeletionOwnershipTransfers` with keys, indexes and restrictive ownership/user/project references. PostgreSQL also enables row-level security and revokes direct client roles' grants. No backfill is included. Review migration and runtime database-role permissions on disposable PostgreSQL and SQL Server before any separately authorized hosted application. Exercise request/approval/rejection/cancellation races, proposal authorization and acceptance, SMTP failure and redelivery, and restart/retry behavior before release.
