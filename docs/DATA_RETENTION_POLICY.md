# Data retention policy

Status: **engineering draft; owner and legal approval required**. Destructive account processing must remain disabled until every `TBD` decision is approved and tested in an authorized disposable environment.

## Retention matrix

| Data category | Current technical behavior | Proposed/required decision | Deletion/expiry mechanism |
| --- | --- | --- | --- |
| Privacy export package bytes | Default 24 hours; effective range 1–168 hours | Confirm user-facing period | Retention worker clears bytes, marks expired and retires active slot; history remains |
| Email/password/MFA action tokens | Individual expiry; expired credential grace defaults to 1 day (1–30) | Confirm security/legal grace | Retention worker removes expired credentials after grace |
| Refresh sessions | Access 15 minutes and refresh 7 days by default; refresh range 1–90 days | Confirm security policy | Rotation, logout, admin status/role change and expiry/revocation |
| Login history | Stored; current engineering docs contemplate up to 365 days | Approve exact duration and legal basis | No automatic deletion unless approved implementation is added |
| General API audit | `Security:AuditRetentionDays` default 2,555 days is historical configuration | Approve categories and duration | Cleanup runs only with `Retention:EnableSecurityAuditCleanup=true` and approved 30–36,500 day value; privacy audit paths are preserved |
| Profile/account | Indefinite while account exists | Define post-closure identity/security/legal retention | Durable deletion scheduling exists; destructive executor remains policy-blocked and disabled by default |
| Projects, membership, drafts, requirements, approvals, revisions | Indefinite | Define owner deletion, shared-project transfer and collaborator notice | Destructive account executor disabled |
| Uploaded documents/images/audio and parsed content | `Storage:RetentionDays` default 365 is configuration, not a general deletion worker | Approve object/database retention and legal hold | Authorized user deletion exists; orphan review requires quarantine/explicit action; no broad auto-delete |
| AI prompts/results/jobs/usage | Indefinite except workflow-specific cleanup | Define content and usage retention per provider/purpose | No approved general deletion |
| Billing/payment/refund/audit | Indefinite | Define tax, fraud, chargeback and accounting retention | Protected from account deletion until approved rules exist |
| Privacy request/audit history | Preserved after package expiry/cancellation/hold | Define statutory audit period | No approved deletion |
| Support incidents/settings/validation telemetry | Indefinite | Define operations/security retention | No approved general deletion |
| Backups/log platform/provider copies | Deployment/provider dependent | Define backup cycle, restore window, log retention and provider deletion commitments | Infrastructure/provider process; not controlled solely by application code |

## Account-deletion approval gate

Current workflow:

1. Verified, enabled user re-enters the password and supplies `DELETE MY ACCOUNT`.
2. One active deletion slot prevents duplicates.
3. A different administrator authenticated under the administrator-MFA policy may approve the request.
4. Approval schedules new requests after `Privacy:DeletionWaitingDays` (approved default 14; bounded 1–90); existing scheduled timestamps are not rewritten. The user may cancel using the current revision until a worker leases execution.
5. Durable execution records attempts, leases, retry scheduling, completion/failure, sanitized failure codes and audit transitions.
6. `Privacy:DeletionExecutionEnabled` defaults to false, and the registered production executor is policy-blocked. A second availability check prevents a due request being leased when the production executor cannot execute; enabling the flag alone cannot delete, anonymize or transfer data. Configured retry attempts are clamped to 1–20 (default 5), after which the request enters a terminal `retry_exhausted` state.

Lifecycle tests cover concurrent workers, cancellation racing a lease, recovery after worker restart/lease expiry, blocked execution, and bounded retry exhaustion. An opt-in native PostgreSQL/SQL Server test validates separate-context worker concurrency when `REQVIORA_TEST_POSTGRES` or `REQVIORA_TEST_SQLSERVER` points to an explicitly disposable database; it was skipped locally because neither endpoint was configured.

Guarded executor infrastructure includes readiness checks, explicit ownership-transfer proposals and recipient acceptance, and an isolated session/refresh-token/MCP revocation component with a transactional checkpoint. The component has no call path from the registered executor. Review the [decision register](ACCOUNT_DELETION_IMPLEMENTATION_2026-12-08.md) for open per-table, object and provider rules.

Remaining owner/legal decisions before the executor can be enabled:

- final notification wording, delivery guarantees and support escalation;
- identity re-verification at execution time;
- ownership transfer or preservation for shared workspaces/projects;
- collaborator content and intellectual-property rules;
- billing, fraud, security, audit, dispute, tax and legal-hold records;
- anonymization versus deletion per table/object/provider;
- provider-side deletion and backup propagation;
- administrator approval roles, separation of duties and emergency cancellation;
- the approved ordering and compensation behavior for guarded cleanup checkpoints;
- final status visibility and support appeal process.

The orchestration foundation is implemented, but the destructive executor must not be implemented or enabled until every rule above is approved. That later executor requires per-table/object/provider idempotency checkpoints, legal-hold decisions, ownership-transfer enforcement, immutable completion evidence, notification/outbox handling, and disposable-environment recovery tests. Do not enable against the existing Supabase database until staging backup/restore and shared-data cases pass.
