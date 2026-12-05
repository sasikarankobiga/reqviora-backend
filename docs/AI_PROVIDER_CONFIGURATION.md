# AI provider configuration

AI is disabled by default. Configure secrets outside Git and enable only after provider/privacy approval.

## Gemini completion

```text
AI__Enabled=true
AI__Provider=Gemini
AI__GeminiApiKey=<secret>
AI__GeminiModel=<approved model ID>
AI__TimeoutSeconds=120
AI__MaxAttempts=3
AI__BaseRetryMilliseconds=250
AI__MaxResponseCharacters=2000000
```

The adapter sends the key in `x-goog-api-key`, disables redirects, bounds timeout/response size, validates structured responses, classifies provider errors, retries only approved transient outcomes, and records attempt/token usage when available. Never put the key in a URL, log, test result or source file.

## OpenAI-compatible completion/voice

```text
AI__Enabled=true
AI__Provider=OpenAICompatible
AI__Endpoint=https://<approved-provider>/v1/
AI__ApiKey=<secret>
AI__Model=<approved completion model>
AI__TranscriptionModel=<approved transcription model>
AI__TranscriptionResponseFormat=auto
```

The endpoint must be direct HTTPS with no embedded credential. Completion/voice clients disable redirects and cookies; sensitive transports remove factory request logging. The voice adapter accepts only bounded audio/media/language inputs and validates JSON/verbose JSON responses. English and Tamil quality requires live acceptance with synthetic, non-personal test audio.

## Google Stitch MCP

```text
Stitch__Endpoint=https://<authorized-mcp-endpoint>/
Stitch__ApiKey=<secret>
Stitch__TimeoutSeconds=120
```

Stitch uses a bounded MCP initialize/tool-discovery/tool-call flow, protected design references and strict project binding. API-key and session headers are redacted; redirects and cookies are disabled. HTML asset retrieval accepts only supported provider contracts/hosts and must never forward the Stitch credential to an asset host. A provider HTTP 401 is a blocker, not permission to bypass authorization.

## Durable jobs

`AIJobs` controls lease, attempts, backoff, timeout, prompt/result bounds and adaptive polling. Jobs persist before execution, use idempotency keys, renew/recover leases, record provider usage, support cancellation and honor shutdown. Keep background workers enabled outside isolated tests.

## Verification status (2026-12-05)

- Focused offline provider/job/document/payment/export/admin tests: 108 passed, 0 failed; 7 native/live checks skipped.
- Local Gemini, Stitch and voice credentials: missing; no live call was attempted.
- Older live results in historical documents do not certify this commit. Run the protected manual workflow against `Kobiga` after pushing and report its exact run URL/SHA.
