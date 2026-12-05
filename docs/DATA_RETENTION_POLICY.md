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
| Profile/account | Indefinite while account exists | Define post-closure identity/security/legal retention | Destructive account executor disabled |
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
4. Approval moves the request to `approved_hold`; the user may cancel using the current revision.
5. `ExecutionEnabled` remains false. No worker deletes, anonymizes or transfers data.

Required owner/legal decisions before an executor can be designed:

- waiting/cooling-off period and how the user is notified;
- identity re-verification at execution time;
- ownership transfer or preservation for shared workspaces/projects;
- collaborator content and intellectual-property rules;
- billing, fraud, security, audit, dispute, tax and legal-hold records;
- anonymization versus deletion per table/object/provider;
- provider-side deletion and backup propagation;
- administrator approval roles, separation of duties and emergency cancellation;
- retry/idempotency checkpoints, partial-failure recovery and completion evidence;
- final status visibility and support appeal process.

After approval, implement with a disabled-by-default feature flag, an explicit scheduled timestamp, a durable idempotent job, table/object/provider checkpoints, immutable audit evidence and tests against disposable data. Do not enable against the existing Supabase database until staging backup/restore and shared-data cases pass.
