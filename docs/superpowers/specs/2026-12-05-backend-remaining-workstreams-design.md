# Backend Remaining Workstreams Design

## Intent

Close the evidence-backed portions of workstreams 01, 02, 04, and 05 without touching the frontend, shared/production infrastructure, external providers, payment enablement, or unapproved destructive data rules.

## Goals

- Record the current GitHub, release, database-security, privacy, and performance state against the exact repository head.
- Add a durable, retry-safe account-deletion lifecycle whose production execution remains disabled and policy-gated.
- Supply a loopback-safe, reproducible HTTP performance harness and measured local evidence.
- Preserve the existing personal-export isolation and security guarantees.

## Non-goals and safety gates

- Do not synchronize or release `main` without release approval.
- Do not weaken RLS or add permissive Supabase Data API policies.
- Do not connect to or load-test a shared database. Live Supabase verification requires an authorized disposable database connection.
- Do not implement project ownership transfer or destructive account erasure until owner/legal rules define retained records, shared ownership, provider deletion, backups, and notifications.
- Do not enable account-deletion execution by default.

## Approaches considered

1. **Immediate destructive deletion implementation.** Rejected because the repository has many restrictive billing, audit, collaboration, and security relationships and the required owner/legal rules are explicitly unapproved.
2. **Documentation-only closure.** Rejected because it would not establish the durable state machine, waiting period, leasing, retry, and failure evidence required for safe later execution.
3. **Policy-gated durable orchestration (selected).** Persist scheduling, leasing, attempts, completion/failure, cancellation, concurrency, and audit transitions now. Keep the production executor disabled and require an approved policy version before any destructive handler can be introduced or enabled.

## Design

`PrivacyRequest` remains the durable aggregate. Deletion requests gain scheduled, running, completed, and failed states plus execution timestamps, lease information, attempts, and a sanitized failure code. Administrator approval schedules the request after a bounded configurable waiting period. The user may cancel until execution is leased. A background worker is registered with the other workers but exits without leasing while `Privacy:DeletionExecutionEnabled` is false.

An `IAccountDeletionExecutor` boundary separates orchestration from destructive policy. The production implementation returns a policy-blocked result and performs no deletion. Worker tests inject deterministic success, retryable failure, and permanent-block results to prove idempotent state transitions and recovery without normalizing unsafe production behavior.

The performance harness accepts a base URI and controlled concurrency levels, defaults to loopback-only targets, records latency percentiles, throughput, errors, and optional process CPU/working-set deltas, and emits JSON. Database-backed and AI-provider workloads remain opt-in and require isolated prerequisites.

## Approval-dependent follow-up

- Configure `main` and `develop` branch protection using the discovered `build-and-test` and `secret-scan` checks with at least one independent approval.
- Approve a release window/version before synchronizing `main`.
- Supply a disposable PostgreSQL/Supabase target for migration, grants, policy, cross-user, transaction, pool, and recovery verification.
- Approve retention, ownership-transfer, legal-hold, notification, and provider-deletion rules before implementing a destructive executor.
