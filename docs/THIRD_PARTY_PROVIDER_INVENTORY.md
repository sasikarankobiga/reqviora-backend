# Third-party provider inventory

This is an engineering inventory, not a final subprocessor list or legal assessment.

| Provider/boundary | Data sent | Purpose | Default state / verification |
| --- | --- | --- | --- |
| Supabase PostgreSQL | application relational data | primary database | Connection required to run; production/native acceptance not performed locally |
| Supabase Storage | private file bytes/metadata and signed-URL operations | optional private object storage | Local storage is default; hosted acceptance requires isolated private bucket credentials |
| Google Gemini | prompts/context and generated response | optional AI generation | `AI:Enabled=false`; adapter tests pass, live acceptance requires approved key |
| Google Stitch MCP | design prompt/project operation and returned design/assets | optional design generation/import | Requires authorized endpoint/key; live asset authorization must not be bypassed |
| OpenAI-compatible endpoint | prompts or audio bytes, model and format | optional completion/voice transcription | Disabled/missing key by default; sensitive clients disable redirects/cookies/request logging |
| HTTP OCR / self-hosted Tesseract | uploaded document/image bytes and language/model metadata | OCR for scanned inputs | `OCR:Enabled=false`; self-hosted gateway is preferred to avoid third-party content transfer |
| SMTP server | recipient email, verification/OTP/recovery content | transactional account email | Missing by default; production requires TLS and secret-backed account |
| ClamAV | uploaded file byte stream | malware detection | Production must require scanner; local real-scanner acceptance is opt-in |
| PayHere | server-created order/customer/contact fields and signed status callbacks | optional payment/refund | Real payment and enforcement disabled; no live payment performed |

For each enabled provider, the owner must approve contract/DPA, region, transfer mechanism, retention/training settings, access controls, quota, incident contacts and deletion procedure.
