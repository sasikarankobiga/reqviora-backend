# REQVIORA V10 backend acceptance

The starting `Varmitha` commit was `dcc8b8bee6b7b0b49e4735265c7a513b9d6b1b12`. This delivery contains backend changes only. Automated fixture passes describe API or component behavior using test data. Live results below refer to the isolated Windows process on port 5266.

## Changes under test

- Policy decision history is account-scoped and paginated. Credential cleanup keeps consent and withdrawal receipts.
- Durable completion jobs record provider-supplied token usage with the job outcome. Old jobs retain null usage. Administrator usage endpoints expose sanitized receipts and totals. Provider transport failures and invalid results terminate without a second retry budget.
- Current and legacy Stitch design routes use the same bounded Google MCP client. The legacy success DTO remains compatible. Upstream quota rejection produces HTTP 429.
- PostgreSQL migration `20261203103909_RecordAiJobProviderUsage` and SQL Server migration `20261203103912_RecordAiJobProviderUsage` add four nullable fields to `AiJobs`. They preserve existing UUIDs, foreign keys and job records.

## Scenario evidence

| No. | Expected outcome | Actual result and evidence |
| ---: | --- | --- |
| 1 | Application starts on development HTTPS | PASS, Kestrel listened on localhost 5266. |
| 2 | Liveness returns 200 | PASS, live HTTP 200. |
| 3 | Readiness reflects dependencies | PASS for failure reporting, live HTTP 503 with a deliberately unavailable database. Healthy readiness is blocked on an authorized isolated database. |
| 4 | Both native database engines connect | Native CI runs disposable PostgreSQL and SQL Server suites. Local live connectivity is blocked on an approved isolated connection. |
| 5 | Registration creates an unverified account without a session | PASS, account security API fixture. |
| 6 | Verification email arrives | BLOCKED, approved SMTP and recipient are required. Delivery failure and resend use fixtures. |
| 7 | Verification consumes the token | PASS, account security API fixture. |
| 8 | Password login starts an email challenge | PASS, dedicated challenge API fixture. |
| 9 | Correct OTP issues a session | PASS, account security API fixture. Actual inbox delivery is blocked. |
| 10 | Invalid OTP is rejected and attempts are limited | PASS, account security API fixture. |
| 11 | Expired OTP fails | PASS, account security API fixture. |
| 12 | Replay and concurrent consumption fail | PASS, account security API fixture. |
| 13 | Password recovery avoids account enumeration and revokes sessions | PASS, account security API fixture. Actual inbox delivery is blocked. |
| 14 | Refresh rotates the credentials | PASS, secure browser session API fixture. |
| 15 | Rotations require matching CSRF and approved CORS | PASS, session fixture and live preflight. Approved origin received 204 with credentials. Denied origin received no CORS grant. |
| 16 | Logout clears cookies and revokes the session | PASS, secure browser session API fixture. |
| 17 | Authorized project creation succeeds | PASS, application and API fixtures. |
| 18 | Project ownership is enforced | PASS, project workflow fixtures. |
| 19 | Unrelated accounts cannot read or edit project data | PASS, project workflow fixtures. |
| 20 | Invitations and roles preserve scoped access | PASS, invitation and membership fixtures. Actual invitation email delivery is blocked. |
| 21 | Reference IDs preserve UUID identity and unique allocation | Covered by native migration and concurrency tests in CI. |
| 22 | PDF and DOCX upload enforces type, size and ownership | Parser format fixtures and generic private upload tests passed. Provider-backed storage and antivirus acceptance are blocked. |
| 23 | Text extraction returns source evidence | PASS, local PDF, DOCX and TXT parser fixtures and document endpoints. |
| 24 | Consent permits OCR and loss of consent blocks external processing | PASS, pipeline and provider HTTP fixtures. Live OCR is blocked. |
| 25 | Voice persists reviewable evidence and cleans up on failure | PASS, voice API/provider fixtures. Live English and Tamil transcription is blocked. |
| 26 | Matching policy version and digest permit a decision | PASS, policy and project workflow fixtures. Actual publication awaits approved text. |
| 27 | Gemini extracts evidence-linked candidates | PASS, Gemini HTTP fixture; live Google request is blocked. |
| 28 | Confirmation enables a candidate to map into a canonical Blueprint | PASS, Gemini-to-Studio API fixture. |
| 29 | Builder suggestions validate before persistence | PASS, durable builder output tests. |
| 30 | AI jobs survive the request and record usage idempotently | PASS, durable job repository and worker fixtures. Accounting covers the final durable attempt. |
| 31 | Cancellation prevents a result from being committed | PASS, durable worker fixtures. |
| 32 | AI quotas return 429 while job polling stays available | PASS, rate-limit API fixtures. Multi-instance enforcement remains open. |
| 33 | Both Stitch generation contracts return valid candidates | PASS, shared MCP HTTP fixture. Live generation is blocked. |
| 34 | Stitch import preserves edits and rejects stale drafts | PASS, API fixture with provider test transport. |
| 35 | Blueprint generation and mapping use confirmed requirements | PASS, workflow fixtures. Live external generation is blocked. |
| 36 | Draft writes enforce optimistic concurrency | PASS, workflow fixtures. |
| 37 | Validation, versioning and approval enforce the expected revision | PASS, approval and workflow fixtures. |
| 38 | Approved drafts reject mutation | PASS, workflow fixtures. |
| 39 | Second Brain reads the approved project data | PASS, Second Brain and export contract fixtures. |
| 40 | Export is revision-bound and authorized | PASS, export fixtures and contract suites. |
| 41 | MCP grants enforce scope and revocation | PASS, MCP grant API fixtures. |
| 42 | Free project allowance is server-authoritative | PASS, project quota fixtures. Activation needs approval. |
| 43 | Hosted PayHere sandbox accepts checkout | BLOCKED, authorized merchant and public HTTPS callback required. Checkout contract fixtures passed. |
| 44 | Signed callback verifies order, currency and amount | PASS with signed fixtures. Actual PayHere callback is blocked. |
| 45 | Verified settlement unlocks the allowed project idempotently | PASS with billing fixtures. Actual paid entitlement is blocked. |
| 46 | Verified refund reverses the matching entitlement | PASS with refund fixtures. Live refund is blocked on sandbox OAuth access. |
| 47 | Administrator session enforces MFA | PASS, account and privilege API fixtures. |
| 48 | Administrator operations enforce authorization and report real records | PASS, administration and queue monitoring fixtures. |
| 49 | Withdrawal stops provider use and survives cleanup | PASS, workflow, worker and retention fixtures. |
| 50 | Subject can request and download an authenticated data export | BLOCKED, user data export workflow remains to be implemented. |
| 51 | Disposable account can request and complete approved deletion | BLOCKED, reauthentication, deletion workflow and retention decisions remain open. |
| 52 | Backup can be restored into an isolated database | Covered by PostgreSQL backup and isolated restore CI drill. SQL Server restore rehearsal remains open. |
| 53 | Application restart preserves data | Durable queue restart/recovery fixtures passed. Live deployment restart is blocked on isolated database and storage. |

## Start the backend on Windows

From the backend root, configure an authorized isolated database and a strong `Jwt__Key` in backend secret configuration. Review the generated PostgreSQL or SQL Server migration and apply it to the matching development engine after taking a backup. Use an approved HTTPS local development certificate.

```powershell
Get-NetTCPConnection -LocalPort 5266 -State Listen -ErrorAction SilentlyContinue
dotnet dev-certs https --check --trust
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Cors__AllowedOrigins__0 = 'https://localhost:3011'
$env:AccountLinks__BaseUrl = 'https://localhost:3011'
dotnet restore .\Reqviora.sln
dotnet run --project .\src\Reqviora.Api --no-launch-profile --urls https://localhost:5266
```

Verify `/health/live`, `/health/ready` and `/swagger/v1/swagger.json`. The smoke check used port 5266 with isolated settings and the development-only worker opt-out. LAN access needs a deployment certificate matching an approved DNS name and exact frontend origin. The workstation IPv4 observed during delivery was `192.168.1.9`. An authorized Windows administrator can scope inbound TLS using `New-NetFirewallRule -DisplayName 'REQVIORA Development API 5266' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5266 -Profile Private -RemoteAddress LocalSubnet`. No firewall rule was applied during verification.

## Configuration and release gates

| Dependency | Configuration names and prerequisites |
| --- | --- |
| Database and signing | `Database__Provider`, `ConnectionStrings__ReqvioraDatabase`, `Jwt__Key`; isolated engine and a reviewed migration plan |
| SMTP | `Smtp__Host`, `Smtp__Port`, `Smtp__UseSsl`, `Smtp__UserName`, `Smtp__Password`, `Smtp__FromAddress`; authorized test mailbox |
| Gemini and Stitch | `AI__Enabled`, `AI__Provider`, `AI__GeminiModel`, `AI__GeminiApiKey`, `Stitch__Enabled`, `Stitch__ApiKey`, `Stitch__TimeoutSeconds`; approved accounts and test inputs |
| OCR and voice | `OCR__Enabled`, `OCR__Endpoint`, `OCR__Provider`, `OCR__ApiKey`, `AI__Endpoint`, `AI__ApiKey`, `AI__TranscriptionModel`; authorized test endpoints |
| Private storage and scanning | `Storage__Provider`, `Storage__RootPath`, `Storage__RequireAntivirus`, `Storage__ClamAvHost`, `Storage__ClamAvPort`; private durable storage and working ClamAV for production |
| PayHere | `Billing__Enabled`, `Billing__Sandbox`, `Billing__MerchantId`, `Billing__MerchantSecret`, `Billing__ReturnUrl`, `Billing__CancelUrl`, `Billing__NotifyUrl`, `Billing__DefaultProjectPriceUsdMinor`; public HTTPS callback to `/api/billing/payhere/notify`. Refunds require `Billing__RefundsEnabled`, `Billing__AppId`, and `Billing__AppSecret`. |
| Policy publication | `Policies__<key>__Published`, `Policies__<key>__Version`, `Policies__<key>__Text`; approved terms, privacy and external AI text |
| Deployment | `Cors__AllowedOrigins__0`, `AccountLinks__BaseUrl`, `DataProtection__KeysPath`, `DataProtection__CertificatePath`, `DataProtection__CertificatePassword`; HTTPS, shared protected keys and approved proxy configuration |

Use the repository [browser and API contract](V10_FRONTEND_API_INTEGRATION_GUIDE.md), [provider acceptance instructions](AI_PROVIDER_INTEGRATION.md), [policy contract](POLICY_CONSENT_API.md), and [usage and throttle contract](AI_REQUEST_LIMITS.md). Complete data rights, policy retention, deployment-specific access verification, distributed throttling and live acceptance before production release.
