# Policy publication and consent records

GET /api/policies returns only explicitly published, versioned policy text and its SHA-256 digest. Configure Policies:{terms|privacy|external-ai}:Published, Version and Text after owner/legal approval. No fabricated legal text is included. GET /api/policies/me reads the authenticated user's decisions for current versions. POST /api/policies/me accepts key, version, sha256 and accepted. Optional external-ai consent can be withdrawn; mandatory legal terms withdrawal requires a separate account process.

Decisions are append-only consumed records in existing AccountActionTokens storage, with distinct purposes 8 and 9; no live authentication token is created. The text digest binds the decision to the exact published content. Old versions are not treated as current acceptance. No database schema change is required for the integer enum values.

`GET /api/policies/me/history?offset=0&limit=50` returns the authenticated account's decisions in newest-first order, including previous versions. The limit is 1–100. Each receipt contains `key`, `version`, `sha256`, `accepted`, and `decidedAt`. Responses use `Cache-Control: no-store`. The authentication-token cleanup retains policy receipts. Decisions that were removed by an older cleanup job require approved backup recovery to reconstruct.

Publish only owner-approved wording. Policy archival and account-level withdrawal need their own release validation.

## Blueprint and document intake

| Request | Provider behavior |
| --- | --- |
| `POST /api/projects/{projectId}/blueprints/generate` | Accepts `expectedConcurrencyToken`, `requirementIds`, and optional `useAi` (default `false`). The default generates locally. Set `useAi: true` to request the configured Blueprint AI provider. |
| `POST /api/projects/{projectId}/documents/{documentId}/parse` | Performs local parsing. A PDF with no extractable text can enter `requires_ocr`. |
| `POST /api/projects/{projectId}/documents/{documentId}/ocr` | Explicit cloud OCR request, with no request body. Returns the existing document DTO. |

Explicit provider requests require current `external-ai` consent and return HTTP 403 when it is missing, withdrawn, or out of date. They return HTTP 503 when the provider is unavailable in this environment. Blueprint generation and cloud OCR use the existing AI submission rate limit.
