# V10 backend verification report

> Historical CI record. Use [BACKEND_TEST_REPORT.md](BACKEND_TEST_REPORT.md) for current local evidence and the current pull request for authoritative remote CI status.

This is a record of observed CI evidence, not a declaration that all changes are release-ready.

| Commit | GitHub Actions run | Observed result |
| --- | --- | --- |
| b7556d2 | 46858227374 | Passed; documentation placeholders corrected the earlier secret-scan failure |
| fd85a69 | 46859274070 | Secret scan passed; build/test job failed in an existing concurrent billing callback test with PostgreSQL deadlock 40P01 |
| dea15b6 | 46859487200 | Passed; includes V10 draft regression and provider migrations |
| 082009e | 46860459591 | Profile API implementation; CI result not yet confirmed when this report was written |
| db82bf7 | 46860596377 | Profile integration regression; CI result not yet confirmed when this report was written |

The failed run at fd85a69 reported 31 application tests passed, 145 infrastructure tests passed and 1 failed, and 203 API integration tests passed. The later successful migration run demonstrates the failure did not reproduce on that run; it does not establish that the concurrent billing issue is permanently resolved.

Check the current branch Actions runs for final evidence. No live provider requests, shared database migrations or local Flutter end-to-end tests were performed as part of the remote changes. Do not report a passing test count for a pending run.

## Local verification on 2026-12-03

- `dotnet restore Reqviora.sln`: passed.
- Debug and Release builds: passed with zero warnings and zero errors.
- Final xUnit suite: 382 passed, 0 failed, 4 skipped. The skips require configured disposable native databases.
- Six contract executables: 236 passed, 0 failed.
- Mandatory email OTP and secure-browser regressions include concurrent single-use consumption, five-attempt lockout, resend/expiry behavior, delivery-failure invalidation, HttpOnly refresh rotation, CSRF and exact-origin credentialed CORS.
- OpenAPI 3.0.4 generated successfully with 161 paths; `/health/live` returned 200 and `/health/ready` correctly returned 503 while the deliberately unavailable database was configured.
- Live SMTP, Gemini, transcription/OCR, private object storage and PayHere calls were not executed because credentials and approved infrastructure were not available.
