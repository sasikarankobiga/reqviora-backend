# AI request limits

The API has local per-account request throttling, separate from payment entitlements.

| Setting | Default | Range |
| --- | --- | --- |
| RateLimiting:AiRequestsPerMinute | 10 | 1–120 |
| RateLimiting:StitchRequestsPerMinute | 6 | 1–120 |

Environment variable overrides use `RateLimiting__AiRequestsPerMinute` and `RateLimiting__StitchRequestsPerMinute`. Invalid values outside the supported range fail startup.

AI job creation, builder-assist creation, requirement extraction, voice transcription and Blueprint generation share the AI submission window. Existing job polling and cancellation do not consume this dedicated window (the general API limit still applies). Modern and legacy Stitch routes share the existing Stitch window. Limits count requests, including failed requests and idempotent replays, not tokens or paid credits. Rejection is HTTP 429 with Retry-After when the limiter supplies it. Do not automatically retry an ambiguous provider operation.

These are per-process fixed windows, not durable provider usage accounting. For multiple API instances, configure and verify the distributed gateway separately. Worker retry limits remain independent. Provider account budgets, token limits and paid-plan credit rules need separately approved values and durable metering; do not represent these HTTP limits as a monthly usage quota.
