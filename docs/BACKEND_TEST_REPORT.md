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

## Latest merged-line verification — 2026-12-05

The current `develop` merge commit is `8e374e721f39e40e0e2158e7856f6684ef0814d0`. Its PR #71 head `b08c1cdf96fef0a50a5076da49a6fb57203dafdd` passed GitHub Actions run [#301](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47491505899), including `build-and-test` and `secret-scan`. The workflow exercised isolated PostgreSQL and SQL Server migration/security checks, backup/restore, HTTPS acceptance, and synthetic OCR/SMTP/ClamAV checks. These results do not represent live Supabase storage, third-party Gemini/Stitch/voice/OCR/SMTP tenants, or a production restore.

The local Release solution suite on this line passed 506 tests, with 20 explicitly skipped native/live checks and 0 failures; offline contract executables passed 236 tests. The skips remain opt-in checks whose prerequisites were not present locally. No production/shared database or real payment was contacted. PR #71's GitHub review list was empty at merge; successful CI does not satisfy independent human review.

Billing scope note: the current API has a disabled PayHere-backed checkout path and **has no distinct DUMMY PAYMENT MODE**. No real payment was accepted. Implementing a dummy checkout safely requires an explicit test-only contract and a decision on whether simulated completion grants any entitlement; do not turn on real billing to fill this gap.

## Exact synchronized Kobiga CI — 2026-12-05

Commit `ee3d82c403f21cfe1a9f85cbe93c0109db7790c1` passed [Backend CI run #304](https://github.com/sasikarankobiga/reqviora-backend/actions/runs/47499099503) after the non-force `Kobiga` fast-forward.

| Execution | Passed | Failed | Skipped | Notes |
| --- | ---: | ---: | ---: | --- |
| Primary xUnit solution | 556 | 0 | 8 | 39 Application, 259 Infrastructure, 258 API integration passed; skips were explicit live provider/infrastructure acceptances. |
| Offline contract executables | 236 | 0 | 0 | Input pipeline 39, Blueprint schema 42, Blueprint contracts 51, Day 03 contracts 51, requirement review 15, review API contracts 38. |
| Native review-store smoke executables | 31 | 0 | 0 | PostgreSQL 15 and SQL Server 16. |
| Isolated provider reruns | 3 | 0 | 0 | Synthetic English/Tamil OCR, real isolated STARTTLS plus single-use OTP, and real isolated ClamAV clean/EICAR checks. |

The workflow also passed Debug and Release builds with zero warnings, NuGet vulnerability audit, EF model checks, read-only PostgreSQL security inspection, PostgreSQL and SQL Server backup/restore drills, HTTPS health/auth/CORS acceptance, production Docker build, Compose validation, load-harness safeguards and Gitleaks. These are not represented as additional unit-test counts.

No fresh local suite result is claimed for this synchronization run: the restore stopped when the workstation disk filled. Only run #304 is the exact-head executable authority.

