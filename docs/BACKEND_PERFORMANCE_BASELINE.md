# Backend performance baseline

Status: local process baseline. Database-backed and provider metrics require an authorized isolated environment.

## Reproduction

Build and start the Release API locally, then run:

```powershell
./tools/performance/Invoke-BackendLoad.ps1 `
  -BaseUri http://127.0.0.1:5266 `
  -Path /health/live `
  -Concurrency 5,10,25,50 `
  -RequestsPerUser 20 `
  -ProcessId <api-process-id> `
  -OutputPath artifacts/performance/liveness.json
```

The harness blocks non-loopback targets unless the operator explicitly supplies `-AllowRemoteIsolatedTarget`. That switch is not authorization: the operator must separately verify the database, accounts, and providers are synthetic and isolated. HTTP redirects are disabled. Each result records request/success/error counts, error rate, elapsed time, RPS, mean/p50/p95/p99/max latency, status counts, and optional API CPU/working set.

## Baseline boundary

The existing 2026-12-05 baseline in [BACKEND_PERFORMANCE_REPORT.md](BACKEND_PERFORMANCE_REPORT.md) measured local liveness and Development OpenAPI delivery with an intentionally unreachable database. It did not claim database, AI, storage, OCR, email, or payment capacity. The controlled multi-concurrency rerun for this work is recorded in [BACKEND_PERFORMANCE_RESULTS.md](BACKEND_PERFORMANCE_RESULTS.md).

Database workloads must run against an isolated migrated PostgreSQL/SQL Server target and synthetic identities. Capture project create/read/update, requirements, blueprint, profile, admin reads, concurrent transactions, pool use, slow query plans, lock waits, CPU, memory, and error rate. Do not use the shared Supabase database.
