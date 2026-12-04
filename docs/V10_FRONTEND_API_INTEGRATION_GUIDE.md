# V10 Frontend API Integration Guide

## Secure browser session contract

Use HTTPS on the same site for the dashboard and API, for example `https://app.example.com` and `https://api.example.com`. List the dashboard's exact origin in `Cors:AllowedOrigins`. Send `credentials: 'include'` on all four browser endpoints. All responses use `Cache-Control: no-store`.

| Method and route | Request | Success | Errors |
| --- | --- | --- | --- |
| `POST /api/auth/browser/login` | JSON `{email,password,deviceId?,otpCode?}`. Reuse the same `deviceId` on the second-factor request. | `200 BrowserAuthResponseDto` and two cookies | `400` validation, `401` login problem, `429` rate limit |
| `GET /api/auth/browser/csrf` | Both cookies | `200 {csrfToken}` | `401` cookies missing or malformed, `429` rate limit |
| `POST /api/auth/browser/refresh` | Both cookies and `X-CSRF-Token`. No request body. | `200 BrowserAuthResponseDto` and two replacement cookies | `401` invalid CSRF or session, `409` concurrent rotation conflict, `429` rate limit |
| `POST /api/auth/browser/logout` | CSRF cookie and `X-CSRF-Token`. The refresh cookie identifies the session to revoke. No request body. | `204` and both cookies cleared | `401` invalid CSRF, `429` rate limit |

`BrowserAuthResponseDto` has exactly `userId`, `email`, `displayName`, `accessToken`, `accessTokenExpiresAt`, `csrfToken`, and `tokenType`. Hold the access token and CSRF proof in memory. The default access lifetime is 15 minutes. The server sets `__Host-reqviora.refresh` and `__Host-reqviora.csrf` as host-only `Secure; HttpOnly; SameSite=Lax; Path=/` cookies with the refresh expiry.

Browser login returns an RFC 9457 problem with `code` on 401. For `second_factor_required`, submit the same email, password, and device identifier with the current code. Use the emailed six digits for ordinary users and the authenticator or recovery code for administrators. This response can also indicate an invalid code or unavailable email delivery. For `email_verification_required`, direct the user to verification. For `invalid_credentials`, return to sign-in. This flow uses the existing password-plus-code retry. A separate challenge ID is not part of this contract.

After reload, get the CSRF proof, then refresh and replace the in-memory access token and proof. Recovery of CSRF proof alone does not authenticate the session. Serialize refresh across tabs where possible. On a 409, recover from the current cookie state with a fresh CSRF read instead of resending an old cookie and proof. Replaying an unexpired, rotated refresh credential revokes its replacement chain. An invalid refresh credential clears the cookies after successful CSRF validation. Other device sessions remain active. Administrator refresh requires a new MFA sign-in under the current backend policy.

Send `Authorization: Bearer <accessToken>` to protected API routes. Self-service session metadata and revocation are under `/api/account-security/sessions`.

## Runtime endpoints

Studio clients can call `GET /api/projects/{projectId}/blueprints/studio-preview` with a bearer access token. The API returns `{draftVersion,projection:{mappingVersion,sourceVersion,blueprint,issues}}` from the current persisted draft version. It returns 404 when no Studio state is saved, 403 across project boundaries, and 400 for an unsupported Studio schema or malformed input.

`studio-blueprint-v1` accepts `studio-v7.1`, `studio-v8.0`, and `studio-v8.2` (the locked V10 format). It projects platforms, screens, feature labels, supported component kinds and navigation. A feature can inherit requirement links from one exact-name match in the current canonical Blueprint. Missing links and unsupported components or rules are reported in `issues`. Studio approval flags are ignored. This endpoint does not write a Blueprint, validate for approval, or project theme, assets and custom interaction behavior. Keep the original Studio draft for editing.

- Development API base URL: `https://localhost:5001` or the URL printed by `dotnet run --project src/Reqviora.Api`.
- OpenAPI JSON: `/swagger/v1/swagger.json`.
- Swagger UI: `/swagger`.
- All JSON uses camelCase. Timestamps are ISO-8601 UTC. Identifiers are GUIDs unless a typed Blueprint identifier such as `REQ-001` or `SCR-001` is explicitly documented.
- Send `Authorization: Bearer <accessToken>` on authenticated calls. Never put access or refresh tokens in URLs.

## Authentication sequence

1. `POST /api/auth/register` with `email`, `password`, and `displayName`.
2. Confirm the emailed token through `POST /api/account-security/email-verification/confirm`.
3. `POST /api/auth/login`; persist `accessToken`, `refreshToken`, and `accessTokenExpiresAt` in the V10 session abstraction, not browser logs or query strings.
4. Refresh through `POST /api/auth/refresh`. Replace both tokens with the rotated pair atomically.
5. Logout through `POST /api/auth/logout` with the refresh token, then erase local credentials even if the network call fails.

Representative login request:

```json
{
  "email": "designer@example.com",
  "password": "<user-password>",
  "deviceId": "stable-client-device-id",
  "otpCode": "<current-otp>"
}
```

The login response contains `accessToken`, `refreshToken`, and `accessTokenExpiresAt`. A verification or MFA requirement is returned as an error contract; the client must not treat it as an authenticated session.

## Profile workflow

- Read: `GET /api/users/me`.
- Change display name: `PATCH /api/users/me/profile` with `{ "displayName": "New Name" }`.
- Upload or replace image: multipart `POST /api/users/me/profile-image`, field name `file`.
- Retrieve image bytes: `GET /api/users/me/profile-image` with bearer auth.
- Remove image: `DELETE /api/users/me/profile-image`.

The profile response preserves `userId`, `email`, `displayName`, `emailVerified`, and `referenceId`, and adds nullable `avatarUrl`. V10 already accepts `avatarUrl` or the legacy alias `profileImageUrl`. Only use the returned URL; never derive a Supabase object path in Flutter. Refresh the profile after upload/removal because signed URLs expire.

Accepted image formats are PNG, JPEG and WebP. The server validates bytes, not the filename, and applies the configured upload limit. Expect `400` for empty/invalid content, `401` without a bearer token, `404` when no image exists, and `413` for an oversized body.

## Project and collaboration workflow

1. List projects with `GET /api/projects`.
2. Create with `POST /api/projects` using the V10 fields `name`, `description`, `industry`, and `primaryPlatform`.
3. Read/update with `GET|PUT /api/projects/{projectId}`. Preserve fields not edited by the current screen.
4. Read overview/progress from `GET /api/projects/{projectId}/overview`.
5. Manage members at `/api/projects/{projectId}/members`; only `Editor` and `Viewer` are assignable through member management.
6. Manage invitations at `/api/projects/{projectId}/invitations`. Token recipients respond at `/api/project-invitations/accept` or `/reject`.

Every project-scoped call is authorization-checked. Treat `403` as insufficient role and `404` as unavailable/not visible; do not infer project existence across users.

## Draft and Studio V10 workflow

The V10 visual editor stores restorable, editor-specific state under `draft.studioV7`:

```json
{
  "draft": {
    "studioV7": {
      "theme": { "primary": "#6750A4", "mode": "light" },
      "screens": [],
      "components": [],
      "navigation": { "entryScreenId": null, "routes": [] },
      "interactions": [],
      "preview": { "device": "desktop" }
    }
  },
  "expectedConcurrencyToken": "<latest-concurrency-token>"
}
```

- Load: `GET /api/projects/{projectId}/drafts/current`. A new project can return `404` until its first save.
- Save/autosave: `PUT /api/projects/{projectId}/drafts/current` with the complete merged draft and latest token.
- History: `GET /api/projects/{projectId}/drafts/versions`.
- Restore: `POST /api/projects/{projectId}/drafts/versions/{version}/restore` with `expectedConcurrencyToken`.
- Continue after approval: `POST /api/projects/{projectId}/drafts/start-after-approval`.

Never save a stale snapshot over a newer one. On `409`, retain unsaved local edits, reload, show a reconciliation flow, and retry with the new token. A successful save returns a new version and token.

`studioV7` is restoration state, not an approval bypass. Before approval, map accepted decisions into the typed builder and Blueprint contracts.

## Eight-step guided builder

Read all typed steps through `GET /api/projects/{projectId}/builder`. Save one validated step at a time with the latest concurrency token:

1. `PUT .../builder/steps/identity-audience`
2. `PUT .../builder/steps/features-screens`
3. `PUT .../builder/steps/navigation`
4. `PUT .../builder/steps/theme-brand`
5. `PUT .../builder/steps/components-layout`
6. `PUT .../builder/steps/interactions-states`
7. `PUT .../builder/steps/ai-design-workspace`
8. `PUT .../builder/steps/review-preview`

Each body is:

```json
{
  "data": {},
  "expectedConcurrencyToken": "<latest-concurrency-token>"
}
```

Run `POST /api/projects/{projectId}/builder/validate` before the approval flow. Field-level validation findings include stable codes and paths; display them against the relevant V10 step.

## Input Intelligence and AI jobs

Use the V10 `AiIntelligenceRepository` paths as the authoritative request shapes for text/document/voice sources, requirement candidates, evidence, clarifications, Blueprint generate/regenerate, and review synchronization. The backend does not fabricate provider results.

Durable job flow:

1. Create with `POST /api/ai/jobs` and a unique idempotency key where the client contract provides one.
2. Poll `GET /api/ai/jobs/{jobId}` with bounded backoff.
3. Show state, progress when present, and stable failure code/message.
4. Cancel with `POST /api/ai/jobs/{jobId}/cancel`.

Provider timeout, retry, lease and terminal-failure behavior is server-owned. The client may retry an idempotent create but must not invent a completed design.

## Blueprint, preview, approval and export

- Current/history: `GET /api/projects/{id}/blueprints/current` and `/versions`.
- Generate/regenerate: `POST .../blueprints/generate|regenerate` with the expected token/revision and editable ID sets.
- Validate: `POST .../blueprints/validate`; poll/read `/validations/{validationId}` if returned by the flow.
- Approved snapshot: `GET .../blueprints/approved` or `/approved/{revisionId}`.
- Approval: `POST /api/projects/{id}/approvals` with the current concurrency token and successful validation ID; list/read from the same route group.
- Export: `POST /api/projects/{id}/exports`, list with `GET`, inspect `/exports/{exportId}`, download `/download`.

Approved revisions are immutable. After approval, create a new draft from the approved revision rather than editing the snapshot. Exports are generated only from authorized approved revisions and include the typed requirements, theme, screens, components, navigation, interactions and Second Brain documentation supported by the current contract.

## Common response handling

| Status | Meaning for V10 |
| --- | --- |
| `200/201/202/204` | Success; respect whether a body is defined |
| `400` | Malformed or domain-invalid request; display validation title/errors |
| `401` | Missing/expired authentication; refresh once, then sign in |
| `403` | Authenticated but not allowed for this project/role |
| `404` | Resource absent or intentionally not visible |
| `409` | Concurrency/idempotency/state conflict; reload and reconcile |
| `413` | Upload exceeds request/storage limit |
| `422` | Semantically invalid typed design where used by a route |
| `429` | Rate/concurrent-operation limit; honor retry guidance |
| `500/502/503/504` | Server/provider failure; preserve local edits and allow safe retry |

Problem responses follow ASP.NET `ProblemDetails`. Do not branch on human-readable English text when a stable status, code or validation path is present.

## Administration and MCP

Administration screens must use the V10 administration repositories and the `/api/admin/...` route groups. These calls require administrator authorization and may require completed MFA; hiding a menu item is not an authorization control. MCP operations use `/api/mcp/v1` plus project grant routes. Grants are scoped to an approved revision, expire, and can be revoked; never store grant secrets in logs or durable browser storage.

## External configuration boundaries

Live email, AI, transcription, OCR, Supabase storage, payment and production database behavior depends on server environment configuration. A missing provider must surface an unavailable/failure state; the frontend must not substitute mock success in API mode. See `V10_BACKEND_SETUP.md` and `V10_BACKEND_HANDOVER.md` for configuration and verified limitations.
