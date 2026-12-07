# Backend independent follow-up — 2026-12-07

Baseline: `7e442115d44cd5d83afe13dc40c0ed95291e7d13` on Kobiga. Scope: backend only; no provider credentials, production data, or deployment changes.

## BE-08: load harness safeguards

The resolved request URI must stay on the configured origin (scheme, hostname and port). Previously an absolute or network-path reference passed as Path could override the checked BaseUri. The harness now validates the resolved URI before reading request data or a token, rejects embedded user information and fragments, and applies the bearer HTTPS rule to the actual target. Response bodies are drained to a null stream with one cancellation deadline covering both headers and body rather than buffered outside the header timeout. The CI assertion helper no longer catches its own expected-failure exception; regression cases cover absolute/authority/port overrides and helper behavior.

## BE-06: MCP readiness

Additional API regression coverage checks authentication on catalog, the exact read-only tool allowlist, missing-grant denial, unlisted-tool denial, and validation bound to the approved revision. The current McpV1Controller exposes custom REST routes, not a standard MCP JSON-RPC transport. These tests do not establish standard MCP client interoperability. A standards-compatible transport or bridge, approved protocol/authentication design, and real-client handshake/tool-call tests are still required. Do not enable the MCP feature in production solely on this evidence.

## BE-07 and remaining gates

The December 6 authorized Gemini/Stitch live adapter run passed, including editable HTML import (Actions run 47615158253). Exact release revalidation remains required: provider workflows are restricted to develop and cannot be bypassed for Kobiga. Hosted database load, live voice/OCR/SMTP/Supabase, deployed backup/restore, antivirus, monitoring, policy approval and independent release approval remain pending.

No local .NET or PowerShell execution is claimed for this follow-up. Verify the exact resulting commit with Backend CI, including the new harness assertions and API integration tests, before release. No claim of full BE-06 or BE-08 closure is made.
