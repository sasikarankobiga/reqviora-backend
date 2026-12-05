# Backend test report

Current evidence date: 2026-12-05 (Asia/Colombo)
Baseline commit: `c58c91d6fe4aafba8fbd5bd76b770a18aa22d7f0` (`Kobiga`, identical to `origin/Kobiga` and `origin/develop` before this completion batch)
Toolchain: .NET SDK 10.0.404; .NET/ASP.NET Core runtime 10.0.15; Windows 10.0.26200 x64

## Final local solution verification

| Check | Command | Result |
| --- | --- | --- |
| Restore | `dotnet restore Reqviora.sln` | PASS |
| Debug build | `dotnet build Reqviora.sln -c Debug --no-restore` | PASS; 0 warnings, 0 errors |
| Release build | `dotnet build Reqviora.sln -c Release --no-restore` | PASS; 0 warnings, 0 errors |
| Solution tests | `dotnet test Reqviora.sln -c Release --no-build --no-restore --logger trx` | PASS; 496 passed, 0 failed, 19 skipped, 515 discovered |

Suite results:

- `Reqviora.Application.Tests`: 39 passed, 0 failed, 0 skipped.
- `Reqviora.Infrastructure.Tests`: 200 passed, 0 failed, 17 skipped.
- `Reqviora.Api.IntegrationTests`: 257 passed, 0 failed, 2 skipped.
- `Reqviora.InputPipeline.ContractTests` is a console contract executable, so `dotnet test` does not count it. It is covered separately in the contract acceptance section added later in this run.

## Skipped solution tests

All 19 skips are opt-in acceptance or native-concurrency tests whose explicit prerequisites were absent; none is reported as passed:

- Native/disposable databases: project invitation concurrency, storage orphan concurrency/upgrade, distributed rate limiting, private-table PostgreSQL hardening, closure migration, business-reference migration, registration conflict, two billing races, and cross-process HTTP rate limiting.
- Live providers/infrastructure: TLS SMTP, Gemini, Stitch, OCR, voice, hosted Supabase private storage, and real local ClamAV.

The exact skipped test names are retained in the ignored execution workspace under the task TRX evidence. No production/shared database or external provider was contacted by the baseline suite.

## Changes verified after the baseline

The personal-data export coverage change was developed test-first:

- RED: `Privacy_export_covers_owned_requirements_documents_privacy_and_security_history` failed because owned project details and required categories were absent.
- GREEN: the focused test passed after adding owned project/requirement/document/segment, privacy-request and user-audit categories.
- Full API integration after the change: 257 passed, 0 failed, 2 skipped (259 total).
- Focused provider/job/document/payment/export/admin infrastructure selection: 108 passed, 0 failed, 7 native/live checks skipped.

Offline contract executables all passed:

- Blueprint contract tests: 51 passed.
- Blueprint schema tests: 42 passed.
- Day 03 contract tests: 51 passed.
- Requirement review tests: 15 passed.
- Review API contract tests: 38 passed.
- Input pipeline contract tests: 39 passed.
- Contract total: 236 passed, 0 failed.

Additional checks completed:

- PostgreSQL EF model snapshot: no pending model changes.
- SQL Server EF model snapshot: no pending model changes (model-only check with a non-secret, unreachable local placeholder; no database connection was made).
- NuGet direct/transitive vulnerability audit: no known vulnerable packages reported.
- Local high-confidence tracked-secret filename/content review: no credential found; CI secret scanning remains required.
- Release runtime: liveness 200; Swagger 200 with 204 paths/224 operations; readiness 503 as expected against the deliberately unreachable database.
- Liveness micro-benchmark: 100/100 successful at concurrency 16, p95 16.30 ms, 3,966.55 requests/s on the documented workstation.

Provider/dependency presence on this workstation: no Gemini/Stitch/voice/OCR/SMTP/Supabase-acceptance/PayHere credentials; no disposable native database variables; Docker, WSL, Tesseract and ClamAV unavailable; Python and Poppler available. Python OCR gateway syntax passed. Actual live-provider, Tamil/English Tesseract, antivirus and native-database results are not claimed.

Native PostgreSQL/SQL Server smoke executables were not run because their required disposable-database variables were absent and the executables perform DDL/writes. Remote CI status is recorded in [BACKEND_FINAL_COMPLETION_REPORT.md](BACKEND_FINAL_COMPLETION_REPORT.md) after GitHub delivery.
