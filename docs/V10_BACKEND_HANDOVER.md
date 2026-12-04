# V10 backend handover

Target branch: Kobiga. The V10 compatibility matrix identifies profile image management as the principal missing backend feature at the audited baseline. Existing domain services are retained rather than duplicated.

## Implementation delivered in the branch

- Existing authentication, project, builder, AI, document, collaboration, approval and export contracts are preserved.
- Profile metadata includes a nullable avatarUrl. The authenticated profile-image routes upload, replace, retrieve and remove private images using the existing storage abstraction.
- Uploads have a 2 MiB limit and PNG/JPEG/WebP signature checks. The checks are not full image decoding or malware detection; keep the configured storage threat scanner active. Never trust client filenames.
- Profile image storage metadata is persisted with an optimistic concurrency check. Replacement cleanup is best effort; storage reconciliation is needed if deletion or the persistence outcome cannot be verified.
- PostgreSQL and SQL Server migrations and snapshots include the new nullable fields.
- Automated regression cases cover V10 editor state persistence, stale writes, approval boundaries and the profile-image lifecycle.

## Frontend integration

Use V10_FRONTEND_API_INTEGRATION_GUIDE.md together with the actual Swagger schema. The avatar URL may be a short-lived signed storage URL or an authenticated API URL. For the authenticated URL, fetch bytes with the current bearer credential and render them in memory; do not put JWTs in query strings. Signed URLs may expire or be returned with a generic storage content type. Refresh the profile or use the authenticated content route if rendering fails.

Editor-specific studioV7 state is for restoration. Accepted design decisions must still be mapped into the typed builder and Blueprint before approval. The client must handle stale concurrency tokens and never bypass validation.

## Release gates

Review V10_BACKEND_SETUP.md and V10_BACKEND_TEST_REPORT.md. Confirm CI passes for the exact head being handed over, apply reviewed migrations in a dedicated environment, and exercise the actual Flutter client against it.

Live AI/transcription, SMTP, OCR, payment and Supabase operations require configured providers and credentials. They are not certified by local or mocked tests. Frontend integration and live provider acceptance remain separate verification tasks. Do not deploy solely on the basis of this document.
