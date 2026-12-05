# Backend data flow

1. A client sends an HTTPS API request. Authentication middleware validates JWT/session state; authorization and rate limits gate the route.
2. Controllers validate bounded DTOs/files and call application/infrastructure services.
3. EF Core persists relational state in PostgreSQL/Supabase (or the supported SQL Server provider). Project/user predicates and database constraints protect ownership and consistency.
4. Private uploads are threat-scanned, stored through local or Supabase private storage, then parsed locally or sent to the configured OCR/voice adapter. Evidence segments are persisted under the project.
5. Optional AI/Stitch jobs persist before execution. Background workers lease jobs, call the configured provider with bounded timeouts/retries, validate results, record usage/outcome and persist completion/failure.
6. SMTP sends account verification/challenge/recovery messages. Provider failures invalidate or preserve challenge state according to the tested workflow and return generic errors.
7. Optional PayHere checkout/callback/refund flows use server-side pricing, signatures, idempotency and audited state. They are disabled in the current local configuration.
8. Exports read only authorized relational/project state, generate a bounded package and return it through an authorized download. Personal export bytes are Data-Protection encrypted and expire.
9. Audit/correlation data records request/security/administrative activity without returning internal exception details.

Secrets enter only through configuration providers and must never flow into responses, logs, exported packages or tracked files.
