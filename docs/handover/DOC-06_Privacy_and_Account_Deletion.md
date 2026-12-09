# DOC-06 — Privacy and account deletion

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Status and approved technical direction
The December 8 remote baseline implements preparation, revision-safe transfer intent, durable checkpoints and guarded credential revocation, but the executor is policy-blocked. December 9 Codex initial report plus subsequent seven-phase and consolidated summaries report additional local engineering, not merged or independently inspected. Production deletion must remain disabled (`Privacy:DeletionExecutionEnabled=false` and `PolicyBlockedAccountDeletionExecutor` registered); local coordinator is reported unregistered. This document is engineering documentation, not approved privacy notice, legal opinion or operational evidence of erasure.

## Request and approval lifecycle
1. Verified user submits current password and explicit phrase DELETE MY ACCOUNT. Receipt and readiness blockers are returned.
2. Independent admin with required MFA reviews; self-approval is prohibited. New approvals use a 14-day minimum/default waiting period; previously scheduled timestamps are not rewritten by the preparation change.
3. User may cancel in permitted pre-execution states using expectedRevision. Shared ownership requires eligible verified active recipient and explicit revision-checked acceptance; proposal alone does not transfer ownership at remote baseline.
4. After waiting, a future separately authorized coordinator must recheck preflight, retention, authority clearance, active lease and dependencies, freeze/drain writers, and use durable checkpoints. This execution is not enabled.
5. Verify all required cleanup and external obligations; preserve minimal approved completion evidence and notifications. Pending work, acknowledgement, missing clearance or retries never equal completion.

## Seven-phase local engineering report
| Phase | Reported local deliverable | Remaining dependency |
| --- | --- | --- |
| 01 Identity/authentication | Disabled FK tombstone, credential and MFA invalidation, token purge, audit redaction, late-write guards | Legal login evidence policy; native triggers/concurrency |
| 02 Projects/workspaces | Personal/shared classification, accepted transfer, invite revocation, guarded personal drafts, workspace cleanup | Immutable/protected references, storage/AI handoff, native verification |
| 03 Documents/media | Retry accounting, version checks, paginated Supabase confirmation, derived reference protection, orphan review | Legacy ownership, retained versions, writer controls |
| 04 AI data | Eligible personal jobs cleanup, shared output preservation, usage minimization, bounded provider retries | Historical provenance, approved usage policy, verified provider adapters |
| 05 Billing/audit/support | Financial dependency checks, authority-backed retention, minimization/evidence, export cleanup | Legal retention, free-text/narrative review, disputes and external records |
| 06 Providers/backups | Confirmation contracts, retries, backup metadata, stronger restore admission | Independent ledger, inventory, recovery/fencing infrastructure |
| 07 Legal holds | Verified hold-event processing, scoped clearance, independent release, append-only migrations, resumption | Actual authoritative system, verification and fencing infrastructure |
| Consolidated review | Orchestration, completion, lease/retry, retention/hold, notification intent and rollback safeguards | Source review and integration, runtime acceptance, legal/provider/operations sign-off |

## Data disposition and invariants
Personal-only projects and files may be deleted after safe prerequisites; shared work stays available and ownership is transferred only with consent. Preserve approved immutable revisions and integrity hashes; display/projection redaction must not silently rewrite signed or archived evidence. The tombstone retains FK integrity, clears original identity/credentials, uses a non-routable replacement identity, and prevents login. Surviving opaque links can still be personal data. For audit, support, financial and policy records, retain only necessary authorized fields and periods. No statutory duration is invented. Real payment credentials held elsewhere require provider action. For ambiguous legacy provenance or other contributors' data, block affected destructive work until disposition is approved.

## Storage, providers and backups
Stage durable delete intents before clearing the last recoverable locator. Confirm current absence, check other references and versioned copies, and reconcile orphan work. Require independent confirmation for external processors; a provider submission/acknowledgement alone does not complete the operation. Backup generations, object versions, logs, exported copies and restore replay require separate inventory and evidence. Keep deletion evidence outside restored snapshots; quarantine restored systems, verify replay, reapply tombstones and prevent revived sessions before releasing traffic. The local restore gate is reported implemented but the actual independent infrastructure is missing.

## Legal hold design
Holds can cover account, project, workspace or resource categories, including financial/provider/backup obligations. Only authenticated authorized authority may issue/release them. Overlap and bulk effects are checked, an appeal does not release a hold, and unavailable or unknown authority fails closed. Require fresh scoped clearance and valid lease before resumption. External asynchronous operations require fencing or a documented safe cancellation boundary. Do not invent legal roles, decisions or evidence.

## Privacy API and user communication
Use the baseline routes in DOC-02. A receipt reflects request status, revision and executionEnabled; readiness is advisory. Exports require verified user/current password, authorized download, bounded package and expiration (baseline 24 hours default). Data Protection encrypts the package; do not expose credentials or another user's records. Notification intent is reported in local review, not verified inbox receipt. Frontend must not imply that an accepted transfer is applied or a blocked request is erased. Recheck the final DTO/OpenAPI after source integration.

## Approval and release gates
Collect actual December 9 source and complete phase reports; review migrations and integration in both providers; verify concurrency, hold races, permissions, restore and retry paths in disposable environments. Obtain owner/legal approval for categories, retention and immutable disposition; provider evidence and independent recovery infrastructure; security/operations sign-off; only then consider a separately approved activation. Current decision is to leave destructive execution blocked. No real account, object or legal hold was changed.

## Evidence and references

- [docs/ACCOUNT_DELETION_IMPLEMENTATION_2026-12-08.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/ACCOUNT_DELETION_IMPLEMENTATION_2026-12-08.md)
- [docs/PRIVACY_CENTER_AND_AI_USAGE_API.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/PRIVACY_CENTER_AND_AI_USAGE_API.md)
- [docs/PROJECT_OWNERSHIP_TRANSFER.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/PROJECT_OWNERSHIP_TRANSFER.md)
- [docs/DATA_RETENTION_POLICY.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/DATA_RETENTION_POLICY.md)
- [docs/PRIVACY_POLICY_DRAFT.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/PRIVACY_POLICY_DRAFT.md)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
