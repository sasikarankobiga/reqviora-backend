# V10 Backend Compatibility Matrix

## Audit scope and evidence

This matrix compares the locked Flutter V10 source at `REQVIORA_Flutter_V10_Locked_Changes` with backend branch `Kobiga` at baseline commit `8c0f663`. The audit covered Flutter routes, API repositories, authenticated profile models, `studioV7` state, workspace/draft adapters, Blueprint bridges, approval/export flows, administration repositories, and their contract tests. Backend evidence came from ASP.NET controllers, request/response records, application services, EF entities/configurations/migrations, and automated tests.

Status meanings: **Implemented** is present and compatible; **Partial** needs the change named in the final columns; **External** is implemented but live verification needs credentials or infrastructure; **N/A** is client-only behavior.

## User and platform operations

| V10 screen or feature | Expected operation | Backend endpoint / DTO contract | Auth | Persistence | Baseline status | Required backend change | Test status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Registration | Create an unverified user and send verification | `POST /api/auth/register`; email, password, displayName; registration result | Anonymous | User + single-use action token | Implemented | None | Existing integration coverage |
| Login | Validate password, then require OTP before issuing credentials | `POST /api/auth/login`; first valid ordinary-user call sends email OTP and returns 401; repeat with `otpCode` | Anonymous | Protected login challenge + attempt count + refresh token + login audit | Implemented | Ordinary users always require email OTP; administrators retain TOTP/recovery MFA | Expiry, resend invalidation/cooldown, five-attempt lockout, replay, concurrency and delivery-failure coverage |
| Refresh/logout | Rotate or revoke refresh tokens | `POST /api/auth/refresh`, `POST /api/auth/logout` | Refresh credential / bearer | Refresh-token family | Implemented | None | Existing integration coverage |
| Secure browser session | Rotate refresh cookies, restore access after reload and require CSRF proof | `POST /api/auth/browser/{login,refresh,logout}` and `GET /api/auth/browser/csrf` | HttpOnly cookies and `X-CSRF-Token` for refresh/logout | Refresh-token rotation, replay revocation scoped to the replacement chain and secure cookies | Backend implemented | Adopt the published contract in the browser client and test same-site HTTPS with exact configured origins | OpenAPI contract, OTP gating, cookie flags, CSRF recovery, scoped revocation and exact-origin CORS |
| Email verification | Request, resend and confirm | `/api/account-security/email-verification/{request,resend,confirm}` | Mixed by operation | Action token | Implemented | None | Existing integration coverage |
| Password recovery/change | Forgot, reset, authenticated change | `/api/account-security/password/{forgot,reset,change}` | Mixed by operation | Password hash, session version, token | Implemented | None | Existing integration coverage |
| Email change | Request and confirm new email | `/api/account-security/email-change/{request,confirm}` | Bearer / token | Action token + normalized email | Implemented | None | Existing integration coverage |
| MFA | Provision/verify user MFA | `POST /api/security/mfa/{provision,verify}` | Bearer | Protected secret and recovery hashes | Implemented | None | Existing integration coverage |
| Current profile | Read identity and optional V10 avatar | `GET /api/users/me`; `UserProfileDto` | Bearer | User | Implemented | None | Integration coverage |
| Display name | Change only the caller's display name | `PATCH /api/users/me/profile`; `{displayName}` | Bearer | User | Implemented | Preserve response compatibility | Existing endpoint; regression required |
| Profile image | Upload/replace, view and remove private avatar | `POST|GET|DELETE /api/users/me/profile-image` | Bearer | User storage path/media type + private storage | Implemented | Provider configuration for live storage | Integration coverage |
| Session management | List/revoke sessions and revoke others | `/api/admin/profile/sessions` for admin self-service; auth refresh/logout for users | Bearer; admin policy on admin routes | Refresh tokens | Implemented for actual V10 calls | None | Existing integration coverage |
| Privacy/policy pages | Render bundled policy text | Client assets/routes | N/A | None | N/A | None | Frontend tests only |

## Projects, collaboration and billing

| V10 screen or feature | Expected operation | Backend endpoint / DTO contract | Auth | Persistence | Status | Required backend change | Test status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| My Projects | List accessible projects | `GET /api/projects`; project summaries | Bearer | Projects + memberships | Implemented | None | Existing integration coverage |
| Create project | Name, description, industry and platform | `POST /api/projects`; `CreateProjectRequest` | Bearer | Project + owner membership/workspace rules | Implemented | None | Existing integration coverage |
| View/edit project | Fetch and update complete project metadata | `GET|PUT /api/projects/{projectId}` | Owner/editor/viewer policy | Project | Implemented | None | Existing integration coverage |
| Archive/delete | Apply existing lifecycle rules | `DELETE /api/projects/{projectId}` where exposed by current controller | Owner | Project graph | Implemented by backend rules; V10 does not issue an incompatible call | None | Existing project tests |
| Project overview/progress | Aggregate project, draft, validation and revision state | `GET /api/projects/{projectId}/overview` | Project member | Project workflow graph | Implemented | None | Existing endpoint tests |
| Members | List, change Editor/Viewer, remove | `GET /api/projects/{id}/members`; `PUT|DELETE /members/{userId}` | Owner for mutation | ProjectMember | Implemented | None | Existing integration coverage |
| Invitations | List/create/resend/revoke and token accept/reject | `/api/projects/{id}/invitations`; `/api/project-invitations/{accept,reject}` | Owner for management; token response rules | ProjectInvitation + membership | Implemented | None | Existing integration coverage |
| Pricing/checkout/status/history | V10 billing workspace | `/api/billing/pricing`; `/api/projects/{id}/billing/{checkout,status,history}` | Bearer + project access | Payment order/transaction/entitlement | Implemented | Provider config only | Existing integration coverage |
| Refund/status detail | Payment detail and refund lifecycle | `/api/billing/payments/{id}` and project refund endpoints | Bearer + project/admin policy | Refund entities/audit | Implemented | Provider config only | Existing service tests |

## Input Studio and AI intelligence

| V10 feature | Expected operation | Backend contract | Auth | Persistence | Status | Required change | Test status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Typed idea/text source | Submit source text and retain evidence | project input-intelligence text/source endpoints | Editor/owner | Draft/source evidence | Implemented | None | Existing contract tests |
| Document upload | Multipart upload, parse and track status | `/api/projects/{id}/documents` and input-intelligence document endpoints | Editor/owner | ProjectDocument, segments, private storage | Implemented | None | Existing parser/storage tests |
| Source retrieval/deletion | List, retrieve and delete permitted sources | project document/input endpoints | Project member; mutation policy | Documents/segments/storage | Implemented | None | Existing integration/service coverage |
| Voice input | Upload/transcribe/review voice content | input-intelligence voice endpoints | Editor/owner | Voice transcript and segments | External | Configure transcription provider for live call | Provider-independent tests exist |
| Requirement extraction | Create extraction job/result from source IDs | `POST /api/projects/{id}/input-intelligence/requirements/extract` and related result routes | Editor/owner | Durable AI job + candidates | External | Configure real AI provider for live success | Adapter/job tests exist |
| Candidate review | List, confirm/reject/edit requirements with evidence | `/api/projects/{id}/requirements/candidates...` | Project member by operation | Review store + evidence | Implemented | None | Contract/review tests exist |
| Clarifications | Create and answer versioned clarification questions | candidate clarification routes | Project member by operation | Review store revisions | Implemented | None | Existing tests |
| AI job monitor | Create, poll and cancel durable jobs | `POST /api/ai/jobs`, `GET /api/ai/jobs/{id}`, `POST /{id}/cancel` | Bearer + owner/project access | AiJob with lease/retry/failure state | External | Provider credentials for live completion | Persistence/adapter tests exist |

## Studio V10, guided builder, preview and delivery

| V10 step or feature | Expected operation | Backend contract | Auth | Persistence | Status | Required change | Test status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Input landing | Save brief/transcript/document references | `PUT /api/projects/{id}/drafts/current` | Editor/owner | Versioned draft JSON | Implemented | None | Existing draft tests |
| Step 1 — identity/audience | Validated identity, goals, roles, audience, platforms | `PUT /api/projects/{id}/builder/steps/identity-audience` | Editor/owner | Typed `GuidedBuilderDocument` in draft | Implemented | None | Validator tests |
| Step 2 — features/screens | Requirements, features and screen definitions | `PUT .../builder/steps/features-screens` | Editor/owner | Typed builder | Implemented | None | Validator/Blueprint tests |
| Step 3 — navigation | Entry screen, routes and navigation semantics | `PUT .../builder/steps/navigation` | Editor/owner | Typed builder | Implemented | None | Validator/Blueprint tests |
| Step 4 — theme/brand | Palette, tokens, typography, spacing, radius, assets and accessibility | `PUT .../builder/steps/theme-brand` | Editor/owner | Typed builder | Implemented | None | Typed theme tests |
| Step 5 — components/layout | Component instances, hierarchy, props, layout and reuse semantics | `PUT .../builder/steps/components-layout` | Editor/owner | Typed builder | Implemented | None | Component validation tests |
| Step 6 — interactions/states | Actions, conditions and UI states | `PUT .../builder/steps/interactions-states` | Editor/owner | Typed builder | Implemented | None | Interaction validation tests |
| Step 7 — AI design workspace | AI suggestions and accepted design decisions | `PUT .../builder/steps/ai-design-workspace` | Editor/owner | Typed builder + durable AI jobs | External | Provider config for live suggestions | Provider-independent tests |
| Step 8 — review/preview | Review choices and completion state | `PUT .../builder/steps/review-preview`; `POST .../builder/validate` | Project member by operation | Typed builder in draft | Implemented | None | Complete-step validation tests |
| `studioV7` visual editor | Restore editor state and preview a canonical Blueprint projection | `GET|PUT /api/projects/{id}/drafts/current` and `GET /api/projects/{id}/blueprints/studio-preview` | Project member / editor | The editor draft is versioned. Projection is read-only. | Partial | Extend mapping to remaining component properties, assets, theme and interactions before approval integration | Legacy and V10 projection, validation, and project isolation tests |
| Draft history/restore | Versions, restore, resume and post-approval fork | `/drafts/versions`, `/versions/{n}/restore`, `/start-after-approval` | Project member by operation | ProjectDraft + DesignDraftVersion | Implemented | None | Existing concurrency/history tests |
| Blueprint current/history | Retrieve/update/generate/regenerate typed design | `/blueprints/current`, `/versions`, `/generate`, `/regenerate` | Project member by operation | Draft graph + Blueprint JSON | Implemented | None | Existing contract tests |
| Blueprint validation | Validate referential integrity and approval readiness | `POST /blueprints/validate`; `GET /validations/{id}` | Project member | Validation run/findings | Implemented | None | Existing validation tests |
| Approved snapshot/history | Immutable approved revision retrieval | `/blueprints/approved` and `/{revisionId}` | Project member | ApprovedRevision | Implemented | None | Immutability tests |
| Approval | Bind approval to current concurrency token and validation | `POST|GET /api/projects/{id}/approvals` | Authorized owner/editor policy | Approval + immutable revision | Implemented | None | Existing integration/service tests |
| Export | Create/list/status/download supported export | `POST|GET /api/projects/{id}/exports`; `GET /{exportId}/download` | Project member + approved revision | ExportRecord/diagnostic | Implemented | None | Integrity/export tests |
| MCP grants/handoff | Issue/revoke scoped grant against approved revision | `/api/projects/{id}/mcp/grants`; `/api/mcp/v1/...` | Owner/admin/scoped grant | McpAccessGrant | Implemented | None | Existing integration tests |

## Administration

V10 administration repositories match the backend route groups for overview, user search/status/role, roles, project search, audit search, security summary, system report/health, platform settings/history/rollback, incidents/history, admin profile/security/sessions/login history, validation trends/categories, AI-job monitoring, export diagnostics, billing/refunds, MFA bootstrap/recovery/provision/verify, and MCP-grant inspection/revocation. These routes require the existing administrator and, where configured, MFA policies. No V10-incompatible administration route was found.

## Confirmed gaps and limitations

1. **External AI/transcription:** contracts, queues, retries and error reporting are implemented; a live success cannot be claimed without configured credentials and reachable providers.
2. **Mail/payment/private storage:** live delivery and provider operations require their environment variables. Provider-independent validation remains testable.
3. **Native databases:** PostgreSQL and SQL Server migrations are generated and model snapshots are checked, but native migration/concurrency execution requires configured disposable databases.
4. **Legal policy content:** the V10 client can render bundled policy pages; backend policy publication/acceptance must not be treated as legally approved until owner-approved wording is supplied.

