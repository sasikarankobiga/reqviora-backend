# Remaining live provider acceptance — updated 2026-12-06

## Historical failure — 2026-12-04

Backend develop 0e0f622 passed full post-merge CI (47276063968). Live AI run 47276379508 passed Gemini and Stitch generation/retrieval; Stitch HTML download failed HTTP 401. The failure is an authorization response, not evidence that the screen does not exist. Do not forward the Stitch key to asset hosts, bypass a login or claim import success. A provider-supported authorized asset mechanism is required. SDK issue https://github.com/google-labs-code/stitch-skills/issues/94 describes a related reported download problem; it does not prove the exact cause.

## Current live AI evidence — 2026-12-06

The later authorized [live provider workflow 47615158253](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47615158253) completed both Gemini_returns_structured_output and Stitch_generates_retrieves_and_imports_screen successfully. Credential probes and PayHere readback were skipped. The earlier HTTP 401 is historical failure evidence, not the current outcome of that live adapter check.

The successful Stitch check covers generation, retrieval and editable HTML import at the backend adapter level. It does not certify authenticated browser editing, persistence, usage accounting, final export or production deployment. Do not send MCP credentials to artifact hosts or bypass authorized retrieval. Reverify the exact release candidate and approved provider configuration before sign-off.

Hosted OCR, English/Tamil transcription, SMTP and Supabase remain separate acceptance gates. Use only the protected authorized environment below; do not enable new providers or expose secrets merely to obtain passing tests.

## New independently selected acceptance tests

In GitHub Settings > Environments > provider-verification, restrict deployments to develop and configure only authorized isolated test providers. Add secrets and variables through the UI, never in source or chat. In Actions > Input and SMTP provider acceptance (manual), choose develop and one provider.

| Mode | Environment variables (non-secret) | Environment secrets |
| --- | --- | --- |
| ocr | OCR_ENDPOINT (full HTTPS recognition URL), OCR_PROVIDER, OCR_MODEL | OCR_API_KEY |
| voice | VOICE_ENDPOINT (HTTPS OpenAI-compatible base URL ending in /), VOICE_MODEL (compatible with configured response format), optional VOICE_RESPONSE_FORMAT (auto, json or verbose_json) | VOICE_API_KEY |
| smtp | SMTP_HOST, SMTP_PORT (STARTTLS port) | SMTP_USERNAME, SMTP_PASSWORD, SMTP_FROM_ADDRESS, SMTP_TEST_RECIPIENT |

OCR uses a synthetic image-only PDF and checks expected text and evidence identity through the production adapter. Voice generates synthetic English and Tamil WAV files locally using eSpeak NG, then checks English keywords and Tamil-script output using the production adapter; this is a minimal language smoke, not accuracy certification. SMTP sends one clearly labelled synthetic message to an explicitly configured authorized test mailbox via TLS, with one attempt. Server acceptance does not prove inbox delivery; verify receipt separately. These tests do not create real user accounts, projects, billing or customer data. No provider credentials are supplied to the build or fixture-generation steps; no raw provider errors, inputs, or recipients are printed. Manual tests can consume quota. Ordinary CI skips the three tests.

## Other release gates

PayHere sandbox requires authorized merchant/API credentials and public HTTPS callback; private storage and ClamAV require a disposable staging environment. Legal policy/retention, destructive data processing, actual inbox receipt, full deployed browser acceptance, load and deployment rollback require owner/infrastructure verification. No destructive work is enabled here. Do not treat any unexecuted test as a pass.

## OCR reliability follow-up
The HTTP OCR adapter now bounds the complete provider response to 2,000,000 decoded characters before JSON parsing, rejects duplicate JSON properties and excessive nesting, and applies the configured timeout through response-body reading. Malformed provider JSON is reported without retaining provider details. An ambiguous timeout is not automatically replayed, while explicit existing transient-status retry behavior is preserved. These changes do not establish live OCR provider acceptance.

## Historical Stitch SDK source review
Google's official SDK implementation [content-handler.ts](https://github.com/google-labs-code/stitch-sdk/blob/main/packages/sdk/src/content-handler.ts) fetches the signed artifact URL directly, without adding API-key or OAuth credentials, and recommends re-fetching the screen for a fresh signed URL on failure. REQVIORA already retrieves the screen immediately before import. The SDK [auth.ts](https://github.com/google-labs-code/stitch-sdk/blob/main/packages/sdk/src/auth.ts) supports API-key or OAuth authentication for Google API clients, not a documented authorization solution for an artifact URL returning HTTP 401. A supported signed URL or provider-authorized artifact access is required; do not send secrets to the asset host or bypass login.

## Sensitive provider HTTP transport
Production DI registrations for OpenAI-compatible completion, voice transcription and OCR now disable automatic redirects, cookie persistence and factory HTTP request logging. Redirect responses are failures, not permission to resend uploaded content to another endpoint. Configure the final approved HTTPS provider URL directly. Registration tests resolve actual factory handlers without contacting providers. Existing Gemini and Stitch transports and public API contracts are unchanged.

## Hosted Supabase staging acceptance

The existing protected manual Input and SMTP provider acceptance workflow now offers `supabase`. Configure environment variable `SUPABASE_ACCEPTANCE_URL` (an explicitly approved, disposable hosted staging project HTTPS origin on supabase.co) and secret `SUPABASE_ACCEPTANCE_SERVICE_KEY` (authorized staging service-role credential). Provision a **private**, dedicated bucket named `reqviora-acceptance` in that project. Never reuse a production project, production key, demo storage or a bucket containing user objects. The test checks bucket metadata before writing, uses the real backend adapter for a random 16-byte synthetic object, compares exact downloaded bytes, checks anonymous denial on both routes, validates and reads the short-lived signed URL without credentials, and finds the object via the cursor-based inventory endpoint. Cleanup deletes only the exact object returned by that run and checks that it is missing. If an upload is interrupted before a path is returned, an orphan may remain; inspect the disposable bucket manually. The fixture-only scanner does not certify deployed antivirus (the real ClamAV CI smoke is separate). The same protected develop-only environment and exactly-one-executed-test requirement apply. Ordinary regression CI does not contact Supabase. A fresh authorized manual execution is necessary; adding this test is not evidence that staging passes.
