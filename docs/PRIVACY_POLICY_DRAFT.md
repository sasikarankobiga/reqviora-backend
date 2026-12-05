# Privacy policy draft

Status: **engineering draft for owner and legal review; not approved legal text**.
Last engineering update: 2026-12-05.

## Who controls the data

REQVIORA's legal entity name, address, privacy contact, applicable jurisdiction, minimum user age, and complaint authority must be supplied and approved before publication.

## Data the backend processes

- Account and profile records include the email address, display name, one-way credential verifier, verification and MFA status, optional private profile image, and account reference.
- Security/session: refresh-token hashes, action-token hashes/protected challenge data, login attempts, device label, IP address, session/revocation state, audit events and recovery-code hashes.
- Project/collaboration: owned projects, workspace/member roles, invitations, drafts, versions, approvals, requirements, clarifications, screens/features/navigation/components and approved revisions.
- Uploaded/input content: document metadata and private objects, parsed text/evidence, OCR results, voice audio/transcripts, user prompts and review decisions.
- AI/provider operations: job state, prompts/results, model/provider identifiers, usage counts, outcome/error codes and consent/policy decisions.
- Delivery/operations: exports, MCP grants, validation findings, support incidents, storage-review observations, platform settings and health/diagnostic records.
- Billing records: orders, transactions, entitlements, refunds and payment audits when billing is used. The backend does not collect card details. Real payment is currently disabled.
- Privacy records: export and deletion-request history, status, timestamps, revisions and approval hold.

See [DATA_INVENTORY.md](DATA_INVENTORY.md) for the engineering inventory.

## Purposes and legal basis

The owner/legal reviewer must map each purpose to the applicable legal basis. Engineering purposes are:

- provide and secure accounts, sessions, collaboration and project workflows;
- process user-supplied requirements and generate reviewed design/Blueprint artifacts;
- store and deliver private uploads/exports;
- detect abuse, malware, unauthorized access and operational failures;
- provide optional external AI/OCR/voice/email/storage/payment functions after configuration and consent;
- meet support, audit, dispute, security and legal obligations approved by the owner.

## External providers

The code contains adapters for Supabase PostgreSQL/storage, Gemini, Google Stitch, an OpenAI-compatible voice/completion service, HTTP OCR (including the self-hosted Tesseract gateway), SMTP, ClamAV and PayHere. A provider receives data only when its feature is enabled/configured and the relevant workflow is invoked. Final provider identities, regions, subprocessor terms, data-use/retention settings and transfer safeguards require owner review. See [THIRD_PARTY_PROVIDER_INVENTORY.md](THIRD_PARTY_PROVIDER_INVENTORY.md).

## Retention

Engineering defaults and approval gates are described in [DATA_RETENTION_POLICY.md](DATA_RETENTION_POLICY.md). The privacy-export package expires after 24 hours by default (configurable 1–168 hours) and its encrypted bytes are cleared. General account/project/document/billing/audit retention is not legally approved. Security cleanup requires an explicit feature switch and approved duration.

## Individual rights

Authenticated, verified users can request an encrypted personal-data export after re-entering the current password. The package includes account/profile data; owned projects and requirements; membership; owned document metadata and extracted segments; billing records associated with the account; login and user audit history; policy decisions; AI usage; and privacy-request history. It excludes password hashes, refresh/action token values or hashes, MFA secrets, API keys and other users' private content.

Users can request deletion only after password reauthentication and the exact confirmation phrase. Requests are idempotent, reviewable, revision-protected, cancellable, audited, and require a separate administrator with administrator MFA. Approval schedules a configurable waiting period. Durable leasing, retry, failure and completion states exist, but execution is disabled by default and the production executor is policy-blocked. A safety guard prevents leasing when the registered executor is unavailable even if the feature switch is mistakenly enabled; retries are bounded and eventually terminate with a sanitized exhaustion code. No data is deleted because retention, shared-project transfer and legal-record rules are not yet approved. Concurrency, cancellation/lease race, restart recovery, policy-block and retry exhaustion have automated lifecycle tests; native provider concurrency remains opt-in and was not run without an isolated database.

Contact, identity-verification, objection/restriction/correction/portability, appeal, response-time, representative, child-safety and regulator procedures require legal/owner completion.

## Security

The backend uses password hashing, mandatory verification/login challenges, signed short-lived JWTs, hashed rotating refresh tokens, session revocation, admin MFA, authorization checks, rate limits, private storage, bounded file/provider processing, antivirus gates, TLS configuration requirements, encrypted Data Protection payloads, audit trails and generic error responses. No system is risk-free; incident notification wording and timelines require an approved incident policy.

## Changes

Policy publication and acceptance are versioned backend records. Material changes must be reviewed, dated, published through the approved process, and presented for any legally required renewed consent.
