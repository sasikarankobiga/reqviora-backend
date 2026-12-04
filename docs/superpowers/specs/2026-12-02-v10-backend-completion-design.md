# REQVIORA V10 Backend Completion Design

## Intent

Make the `Kobiga` backend independently usable by the locked V10 Flutter client without replacing working domain services, weakening approval rules, or changing the frontend. The V10 source is the client contract; the backend remains authoritative for authorization, validation, concurrency, approval, and export.

## Verified current state

- `Kobiga` and `origin/Kobiga` are both at `8c0f663`; the branch is two commits ahead of `origin/develop`.
- The local `global.json` change to SDK `10.0.400` is an uncommitted workstation-only workaround and must never be staged.
- The backend already implements the V10 routes used for authentication, account security, projects, membership and invitations, source intelligence, AI jobs, versioned drafts, eight typed guided-builder steps, Blueprint validation, approval, export, billing, administration, and MCP access.
- Generic drafts preserve the frontend's `studioV7` editor state while typed guided-builder and Blueprint contracts remain the approval boundary.
- V10's authenticated profile parser already accepts `avatarUrl` or `profileImageUrl`, but the backend has no image fields or image lifecycle endpoints. This is the material functional gap found in the supplied source.
- Restore is currently constrained by critically low C-drive free space. Existing restored assets remain available for no-restore verification; the official `10.0.401` repository configuration stays unchanged in Git.

## Goals

1. Add an authenticated, owner-only profile-image lifecycle: upload/replace, retrieve, and remove.
2. Reuse `IFileStorageService`, including Supabase signed URLs in production and protected API streaming as a local fallback.
3. Validate size, declared media type, file signature, and canonical extension; never trust a client filename.
4. Persist only private storage identifiers and verified media type, with PostgreSQL and SQL Server migrations.
5. Keep `UserProfileDto` backward compatible while adding the optional absolute `avatarUrl` consumed by V10.
6. Prove V10 editor state remains isolated in the generic draft and cannot bypass typed approval validation.
7. Document every audited V10 integration path, environment variable, workflow, status code, limitation, and verification result.

## Non-goals

- Modifying the V10 Flutter source or frontend repository.
- Replacing working project, builder, AI, draft, approval, export, billing, admin, or MCP implementations.
- Fabricating AI-provider success without credentials.
- Applying migrations to a shared database.
- Making private storage objects public.

## Approaches considered

### Selected: extend the existing user aggregate and storage abstraction

Store a private object path and verified media type on `User`, expose image lifecycle routes from `UsersController`, and generate a short-lived Supabase URL when supported. This fits the current architecture, keeps ownership intrinsic to the authenticated user, and minimizes schema and API changes.

### Rejected: introduce a generic media table

A reusable media aggregate could support future assets, but the V10 requirement is one current avatar per user. It would add relationships, cleanup states, and authorization surfaces without a verified present need.

### Rejected: store image bytes or public URLs on `User`

Database blobs would bypass the existing storage abstraction. Public URLs would weaken privacy and make replacement cleanup provider-specific.

## Design

`User.ProfileImageStoragePath` and `User.ProfileImageMediaType` are nullable. Upload accepts one multipart file, buffers through the existing storage limit/threat scanner, independently enforces an avatar-specific limit, detects PNG/JPEG/WebP signatures, writes a canonical server-generated filename, commits the new identifier, and then removes the replaced object. A failed database update removes the newly uploaded object.

`GET /api/users/me` and the existing display-name update return the same profile fields plus nullable `avatarUrl`. Supabase returns a short-lived HTTPS signed URL. When signed URLs are unavailable, the backend returns an absolute authenticated content route. `GET /api/users/me/profile-image` streams only the caller's image with `nosniff` and private/no-store caching. `POST /api/users/me/profile-image` replaces it; `DELETE /api/users/me/profile-image` removes it.

The generic draft endpoint continues to store `studioV7` editor-only state. Tests will persist representative theme, screen/component hierarchy, navigation coordinates/routes, interaction, and preview metadata, then verify exact round-trip behavior and stale-token conflict. Typed guided-builder and Blueprint validation remain required for approval and export.

## Security and failure behavior

- Authentication is mandatory for every profile-image route.
- A user can address only `me`; no user-supplied storage path is accepted.
- Allowed formats are PNG, JPEG, and WebP, detected from content bytes.
- Empty, oversized, malformed, or mismatched uploads return `400` or `413` without persistence.
- Storage identifiers are server-generated; original filenames never form a path.
- Replacement is compensating: failed persistence deletes the new object; successful persistence makes the new object authoritative before old-object cleanup.
- Missing images return `404`; responses prohibit sniffing and caching.
- Logs must not contain file bytes, storage credentials, JWTs, or signed URLs.

## Verification

Use test-first integration coverage for authentication, upload, replacement cleanup, invalid signatures, oversize rejection, retrieval, removal, and DTO compatibility. Add provider/model checks for both migrations and a regression test for representative V10 draft data. Run restore/build/test when disk permits, otherwise run no-restore/no-build checks against existing assets and report exact constraints. Verify Swagger generation, repository diff, commits, remote branch, and GitHub Actions without claiming unavailable provider/database checks.
