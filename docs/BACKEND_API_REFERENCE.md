# Backend API reference

REQVIORA exposes an ASP.NET Core REST API. Development Swagger is available at `/swagger`; the OpenAPI document is `/swagger/v1/swagger.json`. The current source has 55 controller files and 220 attributed actions. This document groups the contract; OpenAPI is the field-level authority for the exact running commit.

## Common behavior

- JSON APIs require `Authorization: Bearer <access-token>` unless explicitly anonymous.
- Browser-session refresh/logout additionally require the matching `X-CSRF-Token` proof and secure cookies.
- Errors use `application/problem+json` with a correlation ID.
- API responses use `Cache-Control: no-store`; throttled requests may include `Retry-After`.
- Project routes hide or reject resources outside the caller's owner/member/editor scope.
- Paginated endpoints bound page/offset and page-size/limit values; query-specific filters are declared in OpenAPI.

## Route groups

| Area | Base paths | Summary |
| --- | --- | --- |
| Authentication | `/api/auth`, `/api/account-security`, `/api/security/mfa`, `/api/account-security/sessions` | Registration, verification, login/challenge, browser session/CSRF, refresh/logout, passwords, email change, MFA, session listing/revocation and security history. |
| Users/workspaces | `/api/users`, `/api/workspaces` | Current profile, display name, private profile image, workspace membership. |
| Projects | `/api/projects` | Project CRUD/listing, ownership-scoped retrieval/update/delete. |
| Collaboration | `/api/projects/{projectId}/members`, `/invitations`, `/api/project-invitations` | Members, roles, invitations, resend/revoke/accept/reject. |
| Overview/drafts | `/api/projects/{projectId}/overview`, `/drafts` | Workflow state, current draft, versions, restore, approved-fork start. |
| Guided builder | `/api/projects/{projectId}/builder` | Eight typed steps: identity/audience, features/screens, navigation, theme/brand, components/layout, interactions/states, AI design workspace, review/preview; validation and receipt recovery. |
| Requirements | `/api/projects/{projectId}/requirements`, candidate clarification/review paths | Manual requirements, candidates, evidence review, clarification lifecycle and persistence. |
| Input intelligence | `/api/projects/{projectId}/input-intelligence`, `/documents` | Text/document/voice intake, parsing/OCR/transcription, requirement extraction and source retrieval/deletion. |
| Features/design | `/features`, `/screens`, `/navigation`, `/blueprints`, `/stitch`, `/stitch/designs` under a project | Feature/screen/navigation persistence, Blueprint generation/regeneration/validation/version/approval projection, Stitch generation/retrieval/import. |
| AI jobs/usage | `/api/ai/jobs`, `/api/admin/ai-usage` | Durable create/status/cancel and administrator usage reporting. |
| Approval/export | `/api/projects/{projectId}/approvals`, `/exports` | Approval against current revision, export jobs/status/list/download/expiry. |
| MCP | `/api/projects/{projectId}/mcp/grants`, `/api/mcp/v1`, `/api/admin/mcp/grants` | Scoped approved-revision grants, read-only handoff, administration/revocation. |
| Billing | `/api/billing`, project billing/payment/refund paths, `/api/admin/billing` | Pricing, checkout/status/history, signed notifications, reconciliation/refund administration. Disabled by default; no card data is handled. |
| Privacy/policy | `/api/privacy`, `/api/policies`, `/api/admin/privacy/deletions` | Personal export, deletion request/approval hold/cancel, policy publication/acceptance/withdrawal. Destructive deletion is disabled. |
| Administration | `/api/admin`, plus settings/incidents/validation/system-health/storage/exports/profile subgroups | Dashboard, directories, roles/status, audit, projects, jobs, billing, privacy, incidents, platform settings, validation, health, storage review, export diagnostics and admin profile/security. |
| Health | `/health/live`, `/health/ready` | Anonymous process liveness and dependency/schema readiness. |

## Authentication sequence

1. Register through `POST /api/auth/register`.
2. Request/resend and confirm email verification through `/api/account-security/email-verification/*`.
3. Submit email/password/device context to `POST /api/auth/login`. An ordinary account receives a login OTP challenge; an administrator supplies TOTP/recovery.
4. Resubmit with the challenge/code. Mobile/API clients receive access/refresh credentials; browser clients use `/api/auth/browser/*` so JavaScript never receives the refresh token.
5. Rotate or revoke the session through refresh/logout/session endpoints. Administrator refresh is rejected and requires a fresh MFA login.

## Payment-disabled behavior

`Billing:EnforcementEnabled`, `Billing:CheckoutEnabled`, `Billing:PayHere:NotificationsEnabled`, `Billing:Enabled`, and `Billing:RefundsEnabled` remain false by default. Project creation and use do not require a real payment. Do not enable these settings without approved pricing, credentials, callbacks, and sandbox acceptance.
