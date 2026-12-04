# AI request limits

The API has local per-account request throttling, separate from payment entitlements.

| Setting | Default | Range |
| --- | --- | --- |
| RateLimiting:AiRequestsPerMinute | 10 | 1–120 |
| RateLimiting:StitchRequestsPerMinute | 6 | 1–120 |

Environment variable overrides use `RateLimiting__AiRequestsPerMinute` and `RateLimiting__StitchRequestsPerMinute`. Invalid values outside the supported range fail startup.

AI job creation, builder-assist creation, requirement extraction, voice transcription and Blueprint generation share the AI submission window. Existing job polling and cancellation do not consume this dedicated window (the general API limit still applies). Modern and legacy Stitch routes share the existing Stitch window. Limits count requests, including failed requests and idempotent replays, not tokens or paid credits. Rejection is HTTP 429 with Retry-After when the limiter supplies it. Do not automatically retry an ambiguous provider operation.

The API exposes `Retry-After` through CORS to the configured frontend origins. A browser client can use the header to determine when to re-enable a manual retry.

Cloud OCR uses the AI submission window. The provider transports own their retry budgets. A durable job does not requeue a transport failure, a paid request with an ambiguous provider deadline, or an invalid result. An interrupted worker lease can still be recovered.

## Durable completion usage

`GET /api/admin/ai-jobs/{jobId}/usage` returns provider, operation, account and project identifiers, job reference, status, timestamps, and nullable input, output and total token counts. `GET /api/admin/ai-jobs/usage/summary` groups terminal job counts and reported total tokens by provider. Both require administrator authorization and return no prompts or model outputs. Unknown providers and unavailable counts remain null. The summary includes a sample count so incomplete telemetry is visible.

Gemini and OpenAI-compatible completions report token counts from their response metadata. The counts are captured on the same lease-guarded database update as completion or failure. They describe the final recorded durable attempt. Historical rows and unreported fields remain unknown. Synchronous AI calls, voice, OCR and Stitch are outside this accounting. Pricing and invoicing need independently verified billing data.

These are per-process fixed windows, not durable provider usage accounting. For multiple API instances, configure and verify the distributed gateway separately. Worker retry limits remain independent. Provider account budgets, token limits and paid-plan credit rules need separately approved values and durable metering; do not represent these HTTP limits as a monthly usage quota.
