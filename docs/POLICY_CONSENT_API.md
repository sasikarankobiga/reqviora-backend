# Policy publication and consent records

GET /api/policies returns only explicitly published, versioned policy text and its SHA-256 digest. Configure Policies:{terms|privacy|external-ai}:Published, Version and Text after owner/legal approval. No fabricated legal text is included. GET /api/policies/me reads the authenticated user's decisions for current versions. POST /api/policies/me accepts key, version, sha256 and accepted. Optional external-ai consent can be withdrawn; mandatory legal terms withdrawal requires a separate account process.

Decisions are append-only consumed records in existing AccountActionTokens storage, with distinct purposes 8 and 9; no live authentication token is created. The text digest binds the decision to the exact published content. Old versions are not treated as current acceptance. No database schema change is required for the integer enum values.

This is a recording/publication API, not legal compliance certification. Frontend display and decision capture, policy text archival/retention, account withdrawal flow and gating of all external provider calls still require release integration. Do not publish until wording is approved.
