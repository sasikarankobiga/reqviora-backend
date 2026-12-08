# REQVIORA V10 — release acceptance evidence, 2026-12-08

This is a review of existing GitHub Actions evidence, not a new live-provider execution or release approval. Retain historical failures. Do not treat adapter tests as deployed browser acceptance.

## Verified revisions and scope

| Surface | Tested revision | Evidence | Result |
| --- | --- | --- | --- |
| Backend Varmitha CI | ed0ab4c7b490db99c5851a7005661e0ec5094ad7 | [Backend CI](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47622437279) | PASS |
| Backend develop CI | f153af6e9f1aed85d6aace4d715b334d7a5dfd58 | [Backend CI](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47779346526) | PASS |
| Frontend Varmitha CI | 5dd44b61842d84db0f14d06853f511bf1c517f5b | [Main CI](https://github.com/sasikarankobiga/reqviora-frontend/actions/runs/47997790992) | PASS |
| Isolated frontend/backend browser matrix | Frontend 5dd44b61842d84db0f14d06853f511bf1c517f5b; pinned backend 7e442115d44cd5d83afe13dc40c0ed95291e7d13 | [Matrix attempt 2](https://github.com/sasikarankobiga/reqviora-frontend/actions/runs/47997782584) | Eight jobs PASS; earlier browser attempt failed HTTP 429; no permanent rate-limit correction established |
| Frontend PR #73 | Merged into develop, head observed caf96d06a9385e1fbcc0534c051752e011fb710c | [PR](https://github.com/sasikarankobiga/reqviora-frontend/pull/73) | Merged; [post-merge CI](https://github.com/sasikarankobiga/reqviora-frontend/actions/runs/48002278284) and [integration](https://github.com/sasikarankobiga/reqviora-frontend/actions/runs/48002278314) require final result check |

The full isolated browser run completed, covering typed/document/voice review, approval and historical ZIP, with a loopback input provider. The remaining matrix jobs covered admin, builder, multi-builder, simulated payment, password reset, HTTP and sessions. The pinned backend is not the current backend Varmitha or develop head. Exact release-pair acceptance remains required.

## Hosted provider evidence reviewed

| Gate | Observed result | Evidence and limitation |
| --- | --- | --- |
| Gemini | PASS at backend adapter level | [2026-12-07 live workflow](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47768895054), backend 7e442115d44cd5d83afe13dc40c0ed95291e7d13. Genuine browser review/persistence/export still open. |
| Stitch | PASS at backend adapter level | Same workflow: generation, retrieval and import adapter test. Browser edit/persistence/export still open. |
| English/Tamil voice | PASS at backend adapter level | [2026-12-07 voice acceptance](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47766031091), backend 7e442115d44cd5d83afe13dc40c0ed95291e7d13. Earlier [failed run](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47763643053) retained. Synthetic-language smoke is not accuracy certification or live browser review. |
| SMTP | PASS at server acceptance level | [2026-12-07 SMTP acceptance](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47771669668), backend 7e442115d44cd5d83afe13dc40c0ed95291e7d13. Actual authorized inbox receipt and deployed OTP/recovery flows still open. |
| Supabase private storage | PASS in authorized disposable hosted fixture | [2026-12-07 Supabase acceptance](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47780585593), backend f153af6e9f1aed85d6aace4d715b334d7a5dfd58. Earlier [failed run](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47775970973) retained. Deployed cross-account access and release configuration still open. |
| Hosted OCR | NOT VERIFIED | No successful hosted OCR run established in this review. Local OCR evidence is separate. Use the existing protected manual workflow. |

## Remaining release gates

- Verify post-merge CI and integration against the intended release pair; retain intermittent HTTP 429 failure evidence. Do not weaken backend limits.
- Execute authorized Gemini and Stitch browser workflows (human review, saved edits, reload, approved revision export, usage readback).
- Run hosted OCR with an approved provider and synthetic scanned PDF; verify reviewable results in the browser.
- Confirm receipt in the approved mailbox and deployed registration, OTP and recovery flows; verify live English/Tamil transcript review and storage authorization.
- Verify disposable database backup/restore, deployed antivirus, HTTPS/CORS/CSRF/session behavior, LAN access, performance and rollback.
- Obtain owner sign-off for policy, retention, privacy processing and final UAT. Keep production and full demo gated.
- Payment scope is simulation only; no real PayHere, merchant credentials, or recurring charges are required for this release scope.

Use the existing [protected provider instructions](REMAINING_LIVE_PROVIDER_ACCEPTANCE.md). Do not add or reveal provider secrets, run unapproved external tests, change protected demo resources, or promote unverified tests to PASS. No new code or provider configuration is changed by this evidence record.
