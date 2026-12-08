# Privacy Center and AI usage

All routes in this guide use the existing bearer access token. Use the normal OTP or administrator MFA flow to obtain a session. Responses use `Cache-Control: no-store`. Existing policy, browser session, Gemini, Stitch and durable job DTOs remain compatible.

## Privacy Center

| Method and path | Request | Response |
| --- | --- | --- |
| `GET /api/privacy/requests?offset=0&limit=50` | Bearer token | 200 array of the account's receipts. Limit 1–100. |
| `GET /api/privacy/requests/{id}` | Bearer token | 200 receipt or 404. |
| `POST /api/privacy/exports` | `{currentPassword}` | 201 ready receipt, or 200 for the active export. Requires a verified account and current password. |
| `GET /api/privacy/exports/{id}/download` | Bearer token from the same account | 200 `application/zip` attachment, 404 for a missing or foreign request, or 410 after expiry. Fetch through the authenticated client and save the response as a file. |
| `POST /api/privacy/deletions` | `{currentPassword,confirmation:"DELETE MY ACCOUNT"}` | 201 `pending_review`, or 200 for the active request. Requires verified email, an authenticated session, and the current password. |
| `POST /api/privacy/deletions/{id}/cancel` | `{expectedRevision}` | 200 `cancelled`; accepts `pending_review`, `approved_hold` and `approved_waiting`. Returns 404 for a foreign request, 409 for a stale revision or incompatible state. |
| `GET /api/privacy/deletion-readiness` | Bearer token | Identity, ownership and policy blockers plus eligible active members for owned shared projects. This is advisory and never enables execution. |
| `POST /api/privacy/deletions/{id}/ownership-transfers` | `{projectId,recipientId,expectedRevision}` | Records or updates a proposal for a verified active existing project member; does not change project ownership. |
| `GET /api/privacy/ownership-transfers/incoming` | Bearer token | Pending proposals addressed to the authenticated member. |
| `POST /api/privacy/ownership-transfers/{id}/accept` | `{expectedRevision}` | Explicit recipient acceptance. Acceptance remains a plan until guarded execution is separately approved and enabled. |
| `GET /api/admin/privacy/deletions` | Administrator authorization with MFA | 200 paginated pending review receipts. Accepts `offset` and `limit`. |
| `POST /api/admin/privacy/deletions/{id}/approve` | Administrator authorization with MFA and `{expectedRevision}` | 200 `approved_waiting`; 403 for self-review and 409 for a stale revision or incompatible state. |
| `POST /api/admin/privacy/deletions/{id}/reject` | Administrator authorization with MFA and `{expectedRevision}` | 200 `rejected`; 403 for self-review and 409 for a stale revision or incompatible state. |

Receipts contain `id`, `userId`, `kind`, `status`, `requestedAt`, `updatedAt`, nullable `expiresAt`, nullable `executeAfterAt`, `executionAttempts`, nullable `lastFailureCode`, `revision`, and `executionEnabled`. The default waiting period after approval is 14 days for new schedules. A proposal or acceptance changes the parent request revision. Refresh the request before any later transition. Readiness includes `activeRequestId`, `blockingReasons` and `ownedProjects`, with a nullable `transferStatus` on each project. Transfer receipts include `projectName` for the recipient to identify the project. A cancellation after approval preserves the request record and audit trail. Password rejection returns 403. Invalid requests return 400, and rate-limited requests return 429. Keep passwords and exported bytes out of client logs.

The self-service ZIP contains the account profile, owned-project metadata, the account's memberships, payment order receipts, login outcomes, policy decisions and personal AI attempt metadata. It omits credentials, session secrets, authentication challenges, payment gateway secrets, project source files, collaborator records and raw provider payloads. An oversized account export returns 422. Request support for a reviewed export in that case.

Packages are encrypted with ASP.NET Data Protection and bound to the account and request identifier. The binary payload and receipt are saved atomically in the relational database. Access expires after `Privacy__ExportLifetimeHours` (default 24, effective range 1–168). Downloads require a live bearer session and produce an audit record. Share and persist protected Data Protection keys across instances. Encrypt database backups and apply approved database and backup retention rules.

The retention worker clears only expired privacy package bytes and retires the active download slot. It preserves request history, privacy audits, consent decisions, payment data, and project data. `Retention__SweepMinutes` controls the sweep interval (default 60). `Retention__ExpiredCredentialGraceDays` is the grace period for expired authentication credentials. Existing security audit cleanup now requires `Retention__EnableSecurityAuditCleanup=true` and explicitly approved `Retention__ApprovedSecurityAuditDays` (30–36,500). Privacy audit paths remain excluded. Local storage removes partially written files from a failed upload it created. There is no general orphan deletion against the project's private storage.

## Attempt-based AI usage

| Method and path | Authorization and result |
| --- | --- |
| `GET /api/projects/{projectId}/ai-usage?days=30` | Project owner. 200 usage summary for that project. |
| `GET /api/projects/{projectId}/ai-usage/quota` | Project owner. 200 technical quota contract. |
| `GET /api/admin/ai-usage/summary?projectId=&days=30` | Administrator authorization with MFA. Optional project filter, omitted for all projects. |
| `GET /api/admin/ai-usage/attempts?projectId=&days=30&offset=0&limit=50` | Administrator authorization with MFA. 200 array of attempt receipts. |

The lookback is 1–90 days. The summary is `{from,to,groups}`. Each group has `provider`, `operation`, `attempts`, `successfulHttpResponses`, `unresolved`, `attemptsWithReportedTotal`, and nullable `reportedTotalTokens`. Attempts expose `id`, `userId`, `projectId`, `requestId`, nullable `jobId`, `provider`, `operation`, `outcome`, nullable `httpStatus`, `startedAt`, nullable `finishedAt`, and nullable `inputTokens`, `outputTokens` and `totalTokens`. Lists are newest first. Successful HTTP responses describe transport outcomes. Confirmed requirements and valid AI results still come from their existing application endpoints.

Each outbound metered attempt has one identifier. Retries share the logical request or job identifier and have separate attempt records. A failed final write leaves a durable `started` record for investigation. `unknown` indicates no observed HTTP status. Reported token counts are read only from valid supported provider metadata. Stitch and generic OCR attempt counts may have no token metrics. Historical jobs keep their original final-attempt receipts. Use the attempt endpoints for accounting and the older job endpoints for lifecycle diagnostics. Adding the totals from both sources would double count recorded work.

The quota contract has `partition:"account"`, `windowSeconds`, `apiRequests`, `aiSubmissions`, `stitchRequests`, `rateLimitMode`, and nullable `projectTokenLimit` and `remainingProjectTokens`. Technical limits are separate from paid entitlements. No paid project token allowance is enabled.

## Shared rate limits

Apply the matching provider migration to an approved isolated database before setting `RateLimiting__Mode=Database`. All API instances must use the same primary PostgreSQL or SQL Server database and consistent limits. Database time defines the shared minute and the retry delay. Existing route policies apply. Keep an external ingress limit for network-level protection and anonymous request bursts. Database mode returns 503 if the shared limiter cannot be reached. The liveness endpoint remains available without the limiter.

`Local` remains the default. `DistributedGateway` retains the local guards and requires an independently configured trusted gateway. Database mode changes only request admission. It does not alter authentication, MFA, CORS, provider budgets, or billing rules.
