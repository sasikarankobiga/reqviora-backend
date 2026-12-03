# Standalone admin Flutter integration

## Scope

Compared the nine administration repository classes in REQVIORA_Admin_Only_Flutter_Source(1).zip against the existing ASP.NET controllers on Kobiga. Their principal route groups already exist. No duplicate admin controllers, tables, or authorization policies are needed for the audited paths. Route matching is not a live end-to-end or exhaustive DTO validation.

The supplied ZIP is a standalone design demo: lib/main.dart delegates to admin_demo.dart, which explicitly rejects non-demo execution. The frontend team must integrate its administration feature into the real authentication/session/router shell, or provide an authenticated standalone entry point. Merely changing a compile-time flag will not activate live mode.

## API map

| Flutter repository | HTTP methods and routes | Access |
| --- | --- | --- |
| admin_repository | POST /api/admin/overview, /api/admin/users/search, /api/admin/roles/list, /api/admin/projects/search, /api/admin/audit/search, /api/admin/security/login-summary, /api/admin/system/report, /api/admin/system/health | Bearer and fresh MFA code |
| admin_account_repository | GET /api/admin/users; PUT /api/admin/users/{userId}/status and /role | Administrator |
| admin_billing_repository | POST /api/admin/billing/summary, /transactions, /transactions/{paymentId}, /refunds, /refunds/{paymentId}/review | Administrator; follow existing MFA request DTOs |
| admin_monitoring_repository | GET /api/admin/validation/summary, /trends; GET /api/admin/ai-jobs, /summary, /health, /{jobId} | Administrator |
| admin_export_diagnostics_repository | GET /api/admin/exports/jobs, /jobs/{jobId}, /summary | Administrator |
| admin_mcp_grant_repository | GET /api/admin/mcp/grants, /{grantId}; POST /{grantId}/revoke | Administrator |
| admin_profile_repository | GET and PUT /api/admin/profile; GET /security, /sessions, /login-history; DELETE /sessions/{sessionId}; POST /sessions/revoke-others | Administrator; own profile and sessions |
| admin_settings_incidents_repository | GET /api/admin/settings, /{key}/history; PUT /{key}; POST /{key}/rollback; GET and POST /api/admin/incidents; GET /summary, /{id}, /{id}/history; PUT /{id}/status and /{id}/assignment | Administrator |
| admin_mfa_repository | POST /api/security/admin-mfa/bootstrap/request, /recovery/request, /provision, /verify | Bootstrap and provision use dedicated credentials; recovery requires administrator |

Relative paths within a route group use the prefix in that row. Exact JSON, paging, status filters, concurrency and supported setting keys are defined by current Swagger and the repository source. The legacy admin read routes accept a body containing code (a current six-digit authenticator code), with paging/search in query parameters. Never log the code or include it in a URL.

## Run and security

Follow V10_BACKEND_SETUP.md and configure a reviewed development database. Run the backend at http://localhost:5264 in Development. The admin web demo previously used port 8085; exact loopback origins for that port are included in development CORS alongside 5311. Production CORS is unchanged. The supplied demo is not a production administration app.

For live testing, use a real administrator account configured through Security__AdminEmails__0, with verified email and the existing MFA enrollment workflow. Administrator eligibility is server-controlled; setting a Flutter role or displaying an admin page does not grant access. Do not disable MFA, change the admin allowlist to a wildcard, expose protected fields, or weaken authorization to enable integration.

Use bearer credentials, refresh sessions through the existing authenticated client, and handle 401/403 without exposing protected data. Recovery/provisioning secrets are sensitive and must never be logged. Mutations retain existing business validation, concurrency, auditing and permission checks. Admin directory responses are intentionally metadata-only. Provider-dependent billing, email and AI operations must be tested against authorized sandbox or development services.

## Acceptance checklist

- Anonymous and non-admin requests cannot access admin resources.
- Verified administrators with required MFA can load the overview and all repository screens.
- User status/role mutations, profile sessions, settings changes and incident operations enforce authorization and return expected DTOs.
- Billing/refund and other destructive operations are exercised only with authorized test records.
- Check pagination, empty results, errors, stale revisions and session expiry.
- Confirm actual CI results for the final commit and run Flutter end-to-end tests using the real authenticated entry point.

The added backend regression cases exercise anonymous access across the admin route groups. They do not substitute for authenticated UI acceptance or live provider testing.
## AI provider capabilities

`GET /api/admin/ai-jobs/capabilities` requires administrator authorization. The response separates `completion` from `screenDesign`. Each contains `provider`, `status`, and `supportedOperations`. Completion status reports configuration only. `configured` is possible without a live provider call. Stitch returns `unavailable` with an empty operations list until REQVIORA can route authorized design requests through a supported Stitch integration.
