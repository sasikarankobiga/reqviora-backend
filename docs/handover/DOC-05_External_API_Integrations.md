# DOC-05 — External integrations and infrastructure

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Integration inventory and status
Recorded status is local configuration across different computers, not a single environment certification. Historical evidence is separate from current setup. Do not run live calls, incur charges or enable unapproved providers now.
| ID | Boundary | Recorded current status |
| --- | --- | --- |
| API-01 | Supabase PostgreSQL | Configured on earlier workstation; current exact environment not reverified |
| API-02 | JWT authentication | Local config recorded; not an external provider |
| API-03 | Gemini | Enabled/provider/key/model recorded earlier; no new live acceptance |
| API-04 | Groq voice | Endpoint, model, JSON saved on Lab PC; actual key placeholder, HOLD |
| API-05 | Google Stitch | Key/enabled recorded earlier; endpoint/credentials in target environment not reverified |
| API-06 | Tesseract OCR | Code and container exist; disabled default; Docker/gateway pending |
| API-07 | SMTP | Earlier local Gmail TLS config recorded; actual inbox flow not reverified |
| API-08 | Supabase Storage | Private bucket config recorded earlier; current access unverified |
| API-09 | REQVIORA MCP | Feature disabled; Second Brain approval/client integration HOLD |
| API-10 | ClamAV | Adapter and compose exist; service unavailable on Lab PC |
| API-11 | Backup/recovery | Isolated drill scripts exist; hosted production backup pending |
| API-12 | Logging | JSON/UTC config recorded on home PC; external monitoring pending |

## AI and voice
Gemini completion uses AI:Provider=Gemini, AI:GeminiApiKey and AI:GeminiModel. The inspected OpenAiCompatibleVoiceTranscriber uses AI:ApiKey for Bearer auth, AI:Endpoint as HTTP base and relative `audio/transcriptions`. Groq setup uses https://api.groq.com/openai/v1/ (trailing slash), whisper-large-v3-turbo and response format json. Retain AI:Provider=Gemini for structured generation; never overwrite the separate Gemini key. The adapter sends multipart audio, model, language (`ta` or `en`) and response format, validates text and optional segments, and uses fallback segment if timestamps are absent. JSON does not guarantee segment-level timestamps or transcription accuracy. Current key is pending; do not claim Groq acceptance. Model availability/quality needs later verified provider approval.

Stitch uses bounded MCP initialization, discovery and tool calls with approved endpoint/key and protected design references. Generation, retrieval, import and import-preview are distinct operations; preserve project association, verify asset hosts and never forward the credential to unrelated hosts. Durable AI jobs persist before execution, lease, retry approved transient outcomes, validate provider data and record usage. AI extraction/voice requires applicable consent; user review remains authoritative.

## Document OCR and malware detection
The bundled self-hosted OCR gateway uses Python, Poppler and Tesseract `eng` + `tam` packs. Authenticated multipart PDF input; 25,000,000-byte limit, 20-page limit, 100,000 UTF-16 text-unit limit, 90-second deadline. Gateway requires TLS 1.2+, bearer token at least 32 bytes, and non-root container. Backend OCR settings: OCR:Enabled, Endpoint, ApiKey, Provider=HttpGateway, Model=document-ocr, TimeoutSeconds=120, MaxAttempts=3. Do not enable while endpoint is unavailable. Tamil language packs are not proof of extraction quality.

ClamAV is configured in docker-compose.yml with image clamav/clamav:1.4, internal host clamav and port 3310; health checks and restart policy are present. Storage:RequireAntivirus is false by default but required for production. Do not expose clamd publicly. Scanner outage must not silently permit unsafe uploads in an environment requiring scan. No Docker installation on the low-space Lab PC.

## Email, storage and payment
SMTP settings use TLS, port 587, host, secret-backed username/password and approved sender. Verification, OTP, recovery, invitations and lifecycle notifications use email; SMTP server acceptance is not inbox receipt. Supabase private storage uses Storage:Provider=Supabase, SupabaseUrl, SupabaseBucket, SupabaseServiceKey and SignedUrlSeconds (recorded 300). Earlier configured private bucket `reqviora-storage` has reported 25 MB setting; do not delete existing acceptance bucket. Keep the service key server-side, use authorized signed URLs and track object versions independently of database backup. Real PayHere checkout, callbacks and refunds remain disabled; use existing simulated billing behavior only, no live merchant calls.

## MCP and operational services
The optional stdio bridge binds one approved project UUID and uses REQVIORA_MCP_BASE_URL, REQVIORA_MCP_PROJECT_ID, REQVIORA_MCP_ACCESS_TOKEN and REQVIORA_MCP_GRANT in protected process configuration. It is not a remote Streamable HTTP MCP server. The bridge is tool-scoped/read-only; product approval and real client acceptance remain deferred. Logging records correlation and sanitized errors; configured local JSON console logs are not external alerting/retention proof.

## Provider evidence and privacy
Dec 8 release evidence records earlier successful live adapter checks for Gemini/Stitch/English-Tamil voice and SMTP server acceptance, plus disposable hosted Supabase storage acceptance. Hosted OCR was not verified. Those checks are SHA-specific and not current deployed browser acceptance. Inventory each enabled processor's transmitted data, retention, region, contract, approved deletion method, confirmation and backup obligations. Acknowledgement is not confirmed deletion. Do not infer processor erasure from current object absence. No new provider operations or paid calls were performed.

## Evidence and references

- [docs/AI_PROVIDER_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/AI_PROVIDER_CONFIGURATION.md)
- [docs/OCR_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/OCR_CONFIGURATION.md)
- [docs/SMTP_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/SMTP_CONFIGURATION.md)
- [docs/STITCH_PROVIDER_INTEGRATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/STITCH_PROVIDER_INTEGRATION.md)
- [docs/MCP_STDIO_BRIDGE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/MCP_STDIO_BRIDGE.md)
- [docs/THIRD_PARTY_PROVIDER_INVENTORY.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/THIRD_PARTY_PROVIDER_INVENTORY.md)
- [docs/RELEASE_ACCEPTANCE_EVIDENCE_2026-12-08.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/RELEASE_ACCEPTANCE_EVIDENCE_2026-12-08.md)
- [src/Reqviora.Infrastructure/Services/OpenAiCompatibleVoiceTranscriber.cs](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/src/Reqviora.Infrastructure/Services/OpenAiCompatibleVoiceTranscriber.cs)
- [docker-compose.yml](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docker-compose.yml)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
