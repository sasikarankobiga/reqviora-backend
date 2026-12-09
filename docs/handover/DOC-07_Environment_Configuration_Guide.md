# DOC-07 — Environment and configuration guide

**Version:** 1.0 | **Date:** 09 December 2026 | **Status:** Development handover; not production approval.

## Environment and prerequisites
Use the exact repository SDK pin (`global.json` 10.0.404, latestMajor roll-forward). The active DB is cloud PostgreSQL, so a local database server is not required for ordinary development. Docker is optional for local stack but needed for bundled OCR/ClamAV route. Lab PC has C: low space (0.24 GB reported) and Docker command unavailable; avoid installation there. Lab backend path is `Z:\thani\reqviora-backend`; Codex reports refer to a different `D:\app\reqviora-backend` checkout; home paths may differ. Confirm location before editing. Do not assume secrets or uncommitted files follow Git.

## Safe setup sequence (reference, not authorization to execute)
1. Use an approved machine and exact checkout. `git status -sb` and `git log -1 --oneline` inspect status; if network is unavailable after a successful fetch, `git merge --ff-only origin/develop` can update from already fetched objects when clean and authorized.
2. Check `dotnet --version` against global.json. Do not change the pin merely to accommodate old SDKs.
3. Use approved local development secrets; production must use an approved secret manager. User-secrets are not encrypted and are unsuitable for a shared Lab PC. Never share a raw secret, include it in command history or commit it.
4. Configure the cloud DB from Supabase Connect panel with TLS and approved identity; prefer direct/session pooler as applicable. Compare schema with expected migrations before starting a new binary. Do not apply hosted migrations now.
5. Build/run only when approved; no current testing/hosting authorization. Development Swagger and readiness are useful later, not proof of all provider acceptance.

## Configuration key register
| Key or prefix | Value/purpose (no secrets) |
| --- | --- |
| ConnectionStrings:ReqvioraDatabase | Secret Npgsql connection string from approved Supabase project |
| Database:Provider | PostgreSql; SqlServer is alternate |
| Jwt:Issuer / Audience / Key | Reqviora / Reqviora.Client defaults; key secret, at least 32 characters |
| Jwt:AccessTokenMinutes / RefreshTokenDays | 15 / 7 defaults |
| Cors:AllowedOrigins | Explicit actual frontend origins; HTTPS for production |
| AccountLinks:BaseUrl | Approved HTTPS frontend address for account links |
| ForwardedHeaders | Disabled default; explicit known proxies if enabled |
| Security:AdminEmails | Approved admin allowlist; no wildcard |
| DataProtection:* | ApplicationName=REQVIORA; persistent protected keys, certificate or supported DPAPI mode |
| AI:Enabled / Provider | Default false / OpenAICompatible; intended Gemini provider earlier configured |
| AI:GeminiApiKey / GeminiModel | Separate secret and approved Gemini model |
| AI:Endpoint / ApiKey | Groq URL / secret for voice; key pending on Lab PC |
| AI:TranscriptionModel / TranscriptionResponseFormat | whisper-large-v3-turbo / json recorded |
| AI:TimeoutSeconds / MaxAttempts | 120 / 3 default |
| Stitch:* | Approved endpoint/key/timeout and enabling config |
| OCR:* | Disabled until authenticated HTTPS gateway ready; HttpGateway/document-ocr |
| Smtp:* | TLS, port 587, approved host/sender/credentials |
| Storage:Provider / RootPath | Local default; Supabase reported configured earlier; private artifacts |
| Storage:SupabaseUrl / SupabaseBucket / SupabaseServiceKey | Approved private bucket and server-only key |
| Storage:SignedUrlSeconds | 300 default and recorded setting |
| Storage:ClamAvHost / ClamAvPort / RequireAntivirus | localhost default, 3310, false default; production must require scanner |
| Privacy:DeletionWaitingDays / DeletionExecutionEnabled | 14 / false; keep false |
| Mcp:Enabled | false; HOLD |
| Billing:* | Real enforcement, checkout, callbacks and refunds disabled; simulation only |
| Logging:* | Information default; local JSON/UTC settings previously recorded |

Environment variables use double underscore, for example `AI__TranscriptionModel`. Do not copy all secret values between PCs. For approved non-secret local configuration, example commands are:
```powershell
dotnet user-secrets set "AI:Endpoint" "https://api.groq.com/openai/v1/" --project src/Reqviora.Api
dotnet user-secrets set "AI:TranscriptionModel" "whisper-large-v3-turbo" --project src/Reqviora.Api
dotnet user-secrets set "AI:TranscriptionResponseFormat" "json" --project src/Reqviora.Api
```
These were already saved on the Lab checkout; do not repeat unnecessarily. Actual Groq key must be provided securely on an approved machine, not pasted into chat. No secret-writing command is supplied. Confirm Gemini provider remains selected before using Groq endpoint, since the OpenAI-compatible completion path also uses AI:Endpoint when selected.

## Operational troubleshooting
| Symptom | Safe next check |
| --- | --- |
| Not a git repository | cd to actual repository; do not reinitialize |
| Drive D does not exist | Inspect available drives; use the confirmed Z path on Lab PC |
| GitHub port 443 unavailable | Inspect connectivity; use existing fetched remote ref only if appropriate |
| SDK missing | Check installed SDK and global.json; install on approved machine with space |
| Missing key/placeholder | Check presence without outputting value; configure in trusted environment |
| OCR/ClamAV unavailable | Keep disabled locally; prepare approved container environment later |
| Database schema mismatch | Stop, compare migration history and reviewed SQL; no blind update |
| 401/403/429/503 | Follow authorization, rate-limit or dependency workflow; do not bypass |

## Backup and deployment boundaries
Existing PostgreSQL and SQL Server backup drills are disposable CI only; the PostgreSQL script explicitly requires GitHub Actions loopback fixture and drops its temporary restored DB. Do not execute on hosted Supabase. User reported Free Plan backup screen lacks scheduled backup access; exact plan terms and independent backup policy must be verified before release. Hosting, runtime tests, actual backup/restore and hosted migration remain HOLD. No production setup is performed here.

## Evidence and references

- [global.json](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/global.json)
- [src/Reqviora.Api/appsettings.json](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/src/Reqviora.Api/appsettings.json)
- [docs/LOCAL_SETUP_GUIDE.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/LOCAL_SETUP_GUIDE.md)
- [docs/DATABASE_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/DATABASE_CONFIGURATION.md)
- [docs/OCR_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/OCR_CONFIGURATION.md)
- [docs/SMTP_CONFIGURATION.md](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/docs/SMTP_CONFIGURATION.md)
- [.github/scripts/postgres-backup-restore-drill.sh](https://github.com/sasikarankobiga/reqviora-backend/blob/420b6425d6cda24aa18eb95de4d5589834f09cd8/.github/scripts/postgres-backup-restore-drill.sh)

Evidence basis: backend `develop` at `420b6425d6cda24aa18eb95de4d5589834f09cd8` (08 December preparation baseline, read-only source/document inspection); 09 December local privacy changes are reported by Codex, not independently source-verified. Local configurations are reported across different PCs. No new tests, live calls, migrations, hosting or repository writes were performed for this documentation.
