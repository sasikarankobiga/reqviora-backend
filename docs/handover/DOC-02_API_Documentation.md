# DOC-02 — API reference and integration contracts

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Contract conventions
Base origin is the address printed by the configured API host. Development-only Swagger UI is `/swagger`; OpenAPI JSON is `/swagger/v1/swagger.json`. JSON uses camelCase, ISO-8601 UTC timestamps and GUIDs unless a typed Blueprint ID is specified. Authenticate protected requests with `Authorization: Bearer <access-token>`. Browser refresh/logout also require the matching CSRF proof and cookies. Errors are Problem Details (`application/problem+json`) with correlation ID; responses use no-store. Handle pagination and rate limits instead of bypassing them. This reference covers route families and source-checked core actions, not an exhaustive field-by-field generated OpenAPI specification; exact deployed schema remains authoritative.

## Authentication and account routes
| Method | Path | Purpose |
| --- | --- | --- |
| POST | /api/auth/register | Create account |
| POST | /api/auth/login | Credentials / second factor |
| POST | /api/auth/login/challenge | Challenge login |
| POST | /api/auth/login/challenge/verify | Verify challenge |
| POST | /api/auth/browser/login/challenge/verify | Browser challenge verification |
| POST | /api/auth/refresh | Rotate API refresh credentials |
| POST | /api/auth/logout | Revoke API session |
| POST | /api/auth/browser/login | Cookie-based refresh session |
| GET | /api/auth/browser/csrf | Recover CSRF proof |
| POST | /api/auth/browser/refresh | Rotate browser session |
| POST | /api/auth/browser/logout | Revoke and clear browser cookies |
| POST | /api/account-security/email-verification/request, /resend, /confirm | Verification lifecycle (same prefix) |
| POST | /api/account-security/password/forgot, /change, /reset | Password lifecycle |
| POST | /api/account-security/email-change/request, /confirm | Email change lifecycle |
| GET | /api/users/me | Current profile |
| PATCH | /api/users/me/profile | Update displayName |
| POST, GET, DELETE | /api/users/me/profile-image | Upload, retrieve, remove private image |

Browser login accepts email/password/device context and second factor where required. BrowserAuthResponseDto includes userId, email, displayName, accessToken, accessTokenExpiresAt, csrfToken and tokenType. Refresh token stays in a secure HttpOnly cookie; keep access token and proof in memory, use credentials: include for the browser endpoints and serialize refresh. A 409 rotation conflict requires fresh CSRF/cookie state, not reuse of old credentials. Admin refresh requires fresh MFA login. The baseline includes additional challenge routes; check current DTOs in OpenAPI rather than assuming old challenge formats.

## Project and design routes
In the following table, P means `/api/projects/{projectId}`. Grouped suffixes inherit the indicated prefix. Project routes enforce project-level roles; approval, export creation, metadata and member administration are owner-gated according to the baseline README.
| Method | Path | Purpose |
| --- | --- | --- |
| GET, POST | /api/projects | List/create projects |
| GET, PUT | /api/projects/{id} | Read/update project |
| GET, POST | /api/workspaces | List/create workspaces |
| GET | /api/workspaces/{workspaceId} | Workspace details |
| GET, POST | /api/workspaces/{workspaceId}/members | Membership |
| DELETE | /api/workspaces/{workspaceId}/members/{memberUserId} | Remove member |
| GET | P/members | List members |
| PUT, DELETE | P/members/{userId} | Update/remove member |
| GET, POST | P/invitations | List/create invitations |
| POST | P/invitations/{invitationId}/revoke, /resend | Invitation actions |
| POST | /api/project-invitations/accept, /reject | Recipient decision |
| GET | P/builder | Read builder state |
| POST | P/builder/validate | Validate builder |
| PUT | P/builder/steps/{step} | Save typed step; eight names in DOC-01 |
| GET | P/requirements, P/requirements/{requirementId} | Requirements |
| GET | P/requirements/candidates, /candidates/{requirementId} | Candidate review |
| POST | P/requirements/candidates/manual | Manual candidate |
| POST | P/requirements/{requirementId}/review | Review decision and expectedRevision |
| GET, POST | P/documents | List/upload document (multipart) |
| GET | P/documents/{documentId}, /download | Metadata/content |
| POST | P/documents/{documentId}/parse, /ocr | Document processing |
| POST | P/input-intelligence/requirements/extract | Extract candidates |
| POST | P/input-intelligence/voice/transcribe | Transcribe voice |
| GET, PUT | P/input-intelligence/voice/transcripts/{transcriptId} | Reviewable transcript |
| POST | P/input-intelligence/voice/transcripts/{transcriptId}/review | Confirm/review transcript |
| GET, PUT | P/blueprints/current | Current Blueprint |
| GET | P/blueprints/versions, /studio-preview, /approved, /approved/{revisionId} | Versions and projections |
| POST | P/blueprints/map-studio, /generate, /regenerate, /validate | Blueprint operations |
| GET | P/blueprints/validations/{validationId} | Validation result |
| GET, POST | P/approvals | List/approve |
| GET | P/approvals/{revisionId} | Approval details |
| POST | P/exports/from-revision/{revisionId} | Create export |
| GET | P/exports, P/exports/{exportId}, /download | List/status/download |
| POST | /api/ai/jobs, /api/ai/jobs/builder-assist | Create durable job |
| GET | /api/ai/jobs/{id}, /builder-assist/receipt | Job status/receipt |
| POST | /api/ai/jobs/{id}/cancel | Cancel job |
| POST | P/stitch/generate | Generate candidate |
| POST | P/stitch/designs/{operation} | generate, regenerate, retrieve, import-preview, import |

## Privacy and policy contracts (remote baseline)
| Method | Path | Input or meaning |
| --- | --- | --- |
| GET | /api/privacy/requests | Own receipts; offset/limit |
| GET | /api/privacy/requests/{id} | Own receipt |
| POST | /api/privacy/exports | currentPassword; personal export |
| GET | /api/privacy/exports/{id}/download | Authorized ZIP |
| POST | /api/privacy/deletions | currentPassword, confirmation: DELETE MY ACCOUNT |
| POST | /api/privacy/deletions/{id}/cancel | expectedRevision |
| GET | /api/privacy/deletion-readiness | Advisory blockers |
| POST | /api/privacy/deletions/{id}/ownership-transfers | projectId, recipientId, expectedRevision |
| GET | /api/privacy/ownership-transfers/incoming | Recipient proposals |
| POST | /api/privacy/ownership-transfers/{id}/accept | expectedRevision; intent only at baseline |
| GET | /api/admin/privacy/deletions | Admin MFA, paginated review |
| POST | /api/admin/privacy/deletions/{id}/approve, /reject | Admin MFA and expectedRevision |

Receipt includes id, userId, kind, status, requestedAt, updatedAt, expiresAt, executeAfterAt, executionAttempts, lastFailureCode, revision and executionEnabled. New approvals default to 14 days; execution remains disabled. December 9 local workspace transfer and coordinator changes require regenerated contracts after merge. Do not advertise erasure completion merely from acceptance of a request.

## Other API families and access boundaries
| Family | Base route(s) and responsibility |
| --- | --- |
| MFA and sessions | /api/security/mfa, /api/security/admin-mfa, /api/account-security/sessions; enroll, authenticate, revoke |
| Workflow and design | P/overview, P/drafts, P/features, P/screens, P/navigation; state/version and design data |
| Requirement clarifications | Requirement candidate clarification/review routes; revision and evidence lifecycle |
| MCP | P/mcp/grants, /api/mcp/v1 (catalog, tools/call, prompts), /api/admin/mcp/grants; scoped read-only grants |
| Billing | /api/billing/pricing, P/billing/checkout, P/billing/status, P/billing/history, /api/billing/payhere/notify, simulated billing and refund paths; real payments disabled |
| Policy | /api/policies; publication and acceptance/withdrawal |
| Admin | /api/admin and subgroups for overview, users, roles, projects, audit, billing, AI jobs/usage, privacy, MCP, settings, incidents, validation, storage, exports, system and profile; MFA required |
| Health | GET /health/live; GET /health/ready |

Use the V11 admin guide for admin screen mapping; current OpenAPI specifies individual admin methods, DTOs and paging. The route inventory is based on repository reference plus inspected core controller attributes. It does not assert that every controller action or December 9 uncommitted change has been enumerated.

## Representative requests and client handling
`POST /api/projects/{projectId}/requirements/{requirementId}/review` accepts `{ "expectedRevision": 1, "decision": "accept" }`. The accepted decisions are accept, edit, reject and defer; edit requires editedTitle and editedDescription and returns to suggested. A stale revision returns 409. The server records the reviewer from the authenticated token. Never trust a client-supplied owner ID.

| Status | Client action |
| --- | --- |
| 400 | Display bounded field or validation problem |
| 401 | Reauthenticate or complete the required challenge |
| 403 | Explain access/verification restriction; do not bypass |
| 404 | Treat missing or inaccessible resource as unavailable |
| 409 | Reload latest revision or session state before retry |
| 410 | Expired export; request a new authorized export |
| 413 / 422 | File/request too large or export exceeds bounds |
| 429 | Respect Retry-After and retry policy |
| 503 | Dependency unavailable; do not pretend success |

## Final contract acceptance (deferred)
Export OpenAPI for the exact integrated commit, diff frontend DTOs, verify all route methods, test browser auth/CSRF and role boundaries, then exercise provider-backed flows and privacy receipts with synthetic data. No runtime verification was executed for this package.

## Evidence and references

- [docs/BACKEND_API_REFERENCE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/BACKEND_API_REFERENCE.md)
- [docs/V10_FRONTEND_API_INTEGRATION_GUIDE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/V10_FRONTEND_API_INTEGRATION_GUIDE.md)
- [docs/V11_ADMIN_BACKEND_INTEGRATION_GUIDE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/V11_ADMIN_BACKEND_INTEGRATION_GUIDE.md)
- [docs/PRIVACY_CENTER_AND_AI_USAGE_API.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/PRIVACY_CENTER_AND_AI_USAGE_API.md)
- [docs/final-api-contract-matrix.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/final-api-contract-matrix.md)
- [README.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/README.md)
- [src/Reqviora.Api/Controllers/](https://github.com/sasikarankobiga/reqviora-backend/tree/420b6425d6cda24aa18eb95de4d5589834f09cd8/src/Reqviora.Api/Controllers/)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
