# Billing reconciliation, private storage review and rollout

These endpoints use the existing administrator bearer policy with MFA. Existing checkout, PayHere callback, payment, export, and privacy routes retain their contracts. Reports use `Cache-Control: no-store`.

## API matrix

| Route | Input | Result |
| --- | --- | --- |
| `GET /api/admin/billing/reconciliation` | Optional `projectId`, `offset` (default 0), `limit` (default 15, maximum 25) | 200 modern order reconciliation reports. |
| `GET /api/admin/billing/reconciliation/{orderId}` | Internal payment-order UUID | 200 report or 404. |
| `GET /api/admin/billing/reconciliation/legacy` | Same paging and project filter | 200 legacy orders with original external references and limited-evidence findings. Legacy rows are review-only. |
| `POST /api/admin/billing/reconciliation/{orderId}/apply` | `{expectedRevision,action}` from a current report | 200 `{code:"applied"}` or `{code:"already_applied"}`. A changed or ambiguous record returns 409 `review_required`. |
| `POST /api/admin/storage/orphans/inspect` | `{day:"2026-10-01",recordQuarantine:false}` (UTC day) | 200 inspection. A concurrent quarantine write returns 409 and can be retried. Provider and inventory failures return 503 and leave an audit record with the requested day. |
| `POST /api/admin/storage/orphans/inspect/page` | `{day,recordQuarantine:false,pageSize:100,cursor:null}`. The page size is 1–250. | 200 `{inspection,nextCursor}`. Pass the returned cursor on the next request with the same options. A null cursor means the listing reached its end. |
| `GET /api/admin/storage/orphans/history/{objectId}` | Opaque 64-character object ID. Optional `offset` (default 0) and `limit` (default 50, maximum 100). | 200 recorded object state and append-only transition history, or 404. |

Billing reports contain `orderId`, `orderNumber`, `projectId`, `status`, `amountMinor`, `currency`, `revision`, `findings`, and `availableActions`. The report checks order status, bounded stored notification evidence, provider identity, amount, currency, refund evidence, and the order and project attached to an entitlement.

`restore_missing_entitlement` requires exactly one matching verified settlement entry and its notification audit, no competing settled order, no conflicting entitlement, and no refund or dispute evidence. `revoke_reversed_entitlement` requires recorded verified dispute or refund evidence and targets only the active entitlement for that order and project. The server claims the order revision and rechecks evidence in the transaction. It preserves external payment IDs, payment amounts, order status, transaction history and refund history. Ambiguous or historically incomplete records require administrator review against an authorized gateway statement. Reconciliation does not contact PayHere or execute a charge or refund.

Storage inspections return `day`, `scope`, `truncated`, `ignored`, `quarantineRecorded`, `deletionEnabled`, and `objects`. Objects expose an opaque `objectId`, `modifiedAt`, `state`, `firstObservedAt`, and `reviewDueAt`. States include `referenced`, `protected_recent`, `candidate`, `quarantined`, `review_eligible`, and `incomplete_inventory`. The original single-response scan retains its 500-entry limit and reports an incomplete inventory if exceeded. Use the page route for larger days. Document, voice, avatar, and approved export references protect matching objects across accounts and projects. Personal export packages live in the database.

The page route uses ordinal keyset pagination on local storage and the Supabase `list-v2` cursor on supported private buckets. Unknown names, nested objects, links and unverifiable metadata stay outside quarantine. A valid page can record quarantine even when more pages remain. `nextCursor` is protected, expires seven days after the initial page, and is bound to the administrator, UTC day, storage scope, mode, and page size. A tampered, expired or mismatched cursor returns 400. Retry the same cursor after a 409 or 503. Replaying a page leaves unchanged observations and their histories as-is. If the listing changes behind the cursor, a fresh run is required to see those changes. The listing is advisory and can advance across an empty page when every entry was filtered.

The history response contains `objectId`, `scope`, `day`, `version`, `firstObservedAt`, `protected`, and `events`. Events record `id`, `actorId`, `occurredAt`, the new version, the new observation time and protection state, and available previous values. Existing rows retain their current observation. The first new transition captures its previous values.

An observation records logical quarantine. It keeps the object in place and restarts the waiting period if its version changes or it becomes protected. Dry runs leave quarantine state unchanged. `deletionEnabled` remains false. No storage object is renamed, moved or deleted by inspection or quarantine. The release has no destructive reconciliation action for storage. Any future execution requires owner approval and an atomic workflow that protects against reference creation between the final check and deletion.

## Development backend on Windows

Use an authorized isolated database, a trusted development HTTPS certificate and the backend checkout root. Keep the demo ports 3001 and 5265 outside the development configuration.

```powershell
Get-NetTCPConnection -LocalPort 5266 -State Listen -ErrorAction SilentlyContinue
dotnet dev-certs https --check --trust
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Cors__AllowedOrigins__0 = 'https://localhost:3011'
dotnet restore .\Reqviora.sln
dotnet run --project .\src\Reqviora.Api --no-launch-profile --urls https://localhost:5266
```

Check `/health/live`, `/health/ready` and `/swagger/v1/swagger.json`. Healthy readiness requires the authorized database and its review schema. LAN validation requires the authorized host DNS name, a matching trusted certificate, exact CORS origins, and a Windows administrator's private-network firewall rule.

| Area | Backend settings |
| --- | --- |
| Isolated database and token signing | `Database__Provider`, `ConnectionStrings__ReqvioraDatabase`, `Jwt__Key` |
| Browser and shared keys | `Cors__AllowedOrigins__0`, `AccountLinks__BaseUrl`, `DataProtection__KeysPath`, `DataProtection__CertificatePath`, `DataProtection__CertificatePassword` |
| Shared rate limiting | `RateLimiting__Mode=Database`, `RateLimiting__AiRequestsPerMinute`, `RateLimiting__StitchRequestsPerMinute` |
| Inventory and quarantine | `Storage__Provider`, `Storage__RootPath`, or approved `Storage__SupabaseUrl`, `Storage__SupabaseBucket`, `Storage__SupabaseServiceKey`; `Storage__OrphanMinimumAgeHours` (default 72, minimum 24), `Storage__OrphanQuarantineDays` (default 7, minimum 1) |
| PayHere sandbox | `Billing__Enabled`, `Billing__Sandbox`, `Billing__MerchantId`, `Billing__MerchantSecret`, `Billing__ReturnUrl`, `Billing__CancelUrl`, `Billing__NotifyUrl`, `Billing__DefaultProjectPriceUsdMinor`; sandbox refunds additionally require `Billing__RefundsEnabled`, `Billing__AppId`, `Billing__AppSecret` |
| Other live providers | See [backend acceptance setup](BACKEND_ACCEPTANCE_2026-12-03.md#configuration-and-release-gates) and [Gemini and Stitch setup](AI_PROVIDER_INTEGRATION.md). |

## Release sequence

1. Back up the approved target and rehearse an isolated restore. The previous release added the observation table. Review the additive transition history migration `20261203114544_AddStorageOrphanTransitionHistory` for PostgreSQL or `20261203114547_AddStorageOrphanTransitionHistory` for SQL Server before upgrading. Keep the previous observation table and data.
2. Apply the matching migration on the staging database. On PostgreSQL use `dotnet ef database update --project src/Reqviora.Infrastructure --startup-project src/Reqviora.Api --context ReqvioraDbContext`. On SQL Server set the authorized `REQVIORA_SQLSERVER_CONNECTION` through secret configuration and use `dotnet ef database update --project src/Reqviora.SqlServer.Persistence --startup-project src/Reqviora.SqlServer.Persistence --context SqlServerReqvioraDbContext`.
3. Run staging instances with one protected Data Protection ring and the same application name. Compare liveness and readiness, then verify the shared limiter budget and 429 with `Retry-After` across instances. Verify 503 for API admission during a simulated database outage while liveness stays available.
4. Verify with disposable users and projects. Exercise privacy export and approval hold, payment reconciliation report and one approved synthetic entitlement repair, storage dry-run and logical quarantine, and actual sandbox or provider APIs only with authorized credentials. PayHere callbacks require a publicly reachable authorized HTTPS endpoint at `/api/billing/payhere/notify`.
5. For rollback, preserve the added table and recorded observations. Roll back application binaries after confirming the prior binary is compatible with the additive schema. Keep the database limiter active across all instances or switch as a coordinated deployment to an independently verified gateway. Preserve existing Data Protection keys and financial records.

See [Privacy Center and AI usage](PRIVACY_CENTER_AND_AI_USAGE_API.md) for export expiry, consent and deletion hold. Owner-approved policy and retention are still required before enabling destructive account or storage processing.
