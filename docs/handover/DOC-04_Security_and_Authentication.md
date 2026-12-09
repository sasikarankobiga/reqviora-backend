# DOC-04 — Security and authentication

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Authentication and session design
Password hashes use ASP.NET Identity hashing. Email verification precedes login; ordinary accounts use email OTP, administrators use TOTP or recovery codes rather than email OTP fallback. Login challenges are bounded, context-bound, expiring and single-use. JWT validation checks issuer, audience, signature, lifetime and session state. Default access lifetime is 15 minutes; refresh lifetime is 7 days. Refresh secrets are random, stored by hash, rotated and revoked; replay handling protects the replacement chain. Password reset/email change invalidate relevant sessions. The server rechecks disabled and session state instead of trusting frontend roles.

Browser sessions use Secure, HttpOnly, SameSite=Lax, host-only cookies and double-submit CSRF proof. Use the exact allowed frontend origin, `credentials: include` on browser auth endpoints, and keep access token in memory. Never put tokens in query strings or logs. Administrator access requires administrator role and MFA; fresh MFA may be required for specific operations. Do not grant admin privileges by modifying client state.

## Authorization model
| Role/boundary | Allowed scope |
| --- | --- |
| Anonymous | Explicitly anonymous registration/login/verification and health paths only |
| Authenticated user | Own profile, sessions, privacy and authorized projects |
| Viewer | Read shared project content within membership |
| Editor | Authorized edit, draft save, review/upload and input workflows as defined by route |
| Owner | Project metadata/member administration, approval and export creation; scope-specific checks |
| Administrator | Explicit admin policy and MFA; audited administrative operations |
| MCP grant | One authorized project and approved revision, bounded read-only access |

Access enforcement remains server-side. Validate project/resource identity on each request, including signed URL retrieval and admin metadata. Reject stale revision updates rather than overwriting collaborators. Accept invitations only through verified email-bound tokens. Do not assume workspace membership alone permits every project action.

## Defense-in-depth controls
| Risk | Control described by baseline source/docs |
| --- | --- |
| SQL injection | EF LINQ and parameterized commands on reviewed paths |
| Cross-user access | Owner/member/editor predicates, private objects, scoped grants, RLS and restricted direct table grants |
| Credential exposure | Secret-backed config, provider header redaction, no raw tokens in database/logs |
| Request abuse | Bounded DTOs/files/responses, global/named limits, database limiter fail-closed when selected |
| Unsafe uploads | Media/signature checks, private paths, size bounds, ClamAV integration; production requires antivirus |
| SSRF/credential forwarding | HTTPS provider contracts, redirects/cookies disabled on sensitive clients, asset-host boundaries |
| Error disclosure | Generic Problem Details, correlation ID, no-store and nosniff |
| Session/transport | HTTPS/HSTS outside Development, explicit CORS and trusted proxy list |
| Persistent secrets | Encrypted persistent Data Protection keys; restricted access and recovery |
| Erasure misuse | Verified account/password, explicit phrase, independent admin MFA approval, leases, policy blocks |

## Security verification status
The Dec 5 security audit reports passing build and historical tests; later CI exercised disposable DB and synthetic-provider checks. Dec 8 release evidence reports historic adapter-level provider passes on specific earlier SHAs. None of those proves this exact local December 9 code or current hosted resources. The latest user instruction holds runtime testing, live calls and deployment. ClamAV is not operationally configured on Lab PC; do not claim production file safety. New deletion triggers, authority fencing, restore quarantine and permission behavior require native verification. A minimal tombstone with surviving FK/opaque ID links is pseudonymized, not necessarily anonymous.

## Release security checklist (deferred)
Require exact-commit CI and secret scan, independent review/branch protection, protected secret manager, HTTPS and allowed hosts, least-privilege DB roles, native RLS and cross-account tests, admin MFA, CSRF and session replay checks, file scanner and safe storage verification, provider contracts, audit minimization, restore evidence and policy approvals. Do not weaken authorization or set public Development to bypass hosted validation. Report security issues without publishing credentials or personal data.

## Evidence and references

- [docs/SECURITY_AUDIT.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/SECURITY_AUDIT.md)
- [docs/V10_FRONTEND_API_INTEGRATION_GUIDE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/V10_FRONTEND_API_INTEGRATION_GUIDE.md)
- [docs/RLS_ACCESS_CONTROL_REPORT.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/RLS_ACCESS_CONTROL_REPORT.md)
- [docs/RELEASE_ACCEPTANCE_EVIDENCE_2026-12-08.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/RELEASE_ACCEPTANCE_EVIDENCE_2026-12-08.md)
- [docs/PROJECT_OWNERSHIP_TRANSFER.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/PROJECT_OWNERSHIP_TRANSFER.md)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
