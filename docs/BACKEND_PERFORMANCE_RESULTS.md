# Backend performance results

Evidence date: 2026-12-05. `tools/performance/Invoke-BackendLoad.ps1` was run against the follow-up Release API build locally. This is a short loopback liveness smoke/load sample, not a production benchmark.

## Local Release liveness concurrency

The Release API was started on `http://127.0.0.1:5264` with .NET 10, background workers disabled, and an intentionally unreachable PostgreSQL endpoint. Five warm-up requests preceded each measured run. Each synthetic user sent one simultaneous liveness request; the total measured requests were 90, below the fixed 120/minute per-IP limiter.

| Concurrent users | Success | Error | RPS | Mean | p50 | p95 | p99 | Max | Working set after batch |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 5 | 5 | 0 | 867.42 | 2.77 ms | 2.77 ms | 2.91 ms | 2.91 ms | 2.91 ms | 89.3 MiB |
| 10 | 10 | 0 | 5,019.83 | 1.41 ms | 1.37 ms | 1.90 ms | 1.90 ms | 1.90 ms | 89.3 MiB |
| 25 | 25 | 0 | 7,584.03 | 2.21 ms | 2.17 ms | 3.07 ms | 3.20 ms | 3.20 ms | 89.6 MiB |
| 50 | 50 | 0 | 7,751.46 | 4.18 ms | 4.20 ms | 6.22 ms | 6.37 ms | 6.37 ms | 89.7 MiB |

All responses were HTTP 200. CPU deltas were 0–0.047 process CPU seconds; reported CPU percentages ranged 0–100% due very short samples and timer/accounting resolution. They are not meaningful capacity measurements. These loopback liveness results are a regression reference, not production capacity evidence.

## Protective limiter result

A separate sustained run used 20 requests per user. The first 5-user batch returned 100/100 HTTP 200. With the same IP and fixed window, only 15 of the next 200 requests succeeded and 185 returned HTTP 429; subsequent 25- and 50-user batches were entirely HTTP 429. This confirms the configured per-partition global limiter caps the workload. Those contaminated batches are intentionally excluded from the latency comparison above.

## Result classification

- Local liveness concurrency: measured as above; 90/90 measured requests succeeded after five warm-ups.
- Database-backed API latency, pool use, SQL plans, lock contention: blocked—no authorized isolated PostgreSQL or SQL Server target is configured.
- AI worker throughput with mock provider: functional durability/polling/retry/cancellation tests exist; queue latency and resource throughput measurement is blocked by the same isolated database prerequisite.
- External AI/OCR/email/storage/payment performance: out of scope for load and disabled to prevent costs or shared-system impact.

The harness now permits GET/POST/PUT/PATCH/DELETE, supports bounded request-body files and bearer tokens supplied only by environment variable, rejects unsafe non-loopback targets by default, and requires HTTPS for remote bearer-token tests. Its safety/result-contract checks pass locally. The harness does not create synthetic users, database fixtures, or provider calls; those require explicit isolated test infrastructure.

No production capacity or optimization claim is made until before/after measurements run on the same isolated workload and environment.
