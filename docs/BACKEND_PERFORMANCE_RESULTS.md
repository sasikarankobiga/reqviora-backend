# Backend performance results

Evidence date: 2026-12-05. This file is populated from `tools/performance/Invoke-BackendLoad.ps1` after the exact branch Release build is started locally.

## Local Release liveness concurrency

The Release API was started on `http://127.0.0.1:5267` with .NET 10, background workers disabled, and an intentionally unreachable PostgreSQL endpoint. Five warm-up requests preceded the measured run. Each synthetic user sent one simultaneous liveness request so the combined 95 requests remained below the fixed 120/minute per-IP limiter.

| Concurrent users | Success | Error | RPS | Mean | p50 | p95 | p99 | Max | Working set after batch |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 5 | 5 | 0 | 1,010.49 | 2.49 ms | 2.50 ms | 2.58 ms | 2.58 ms | 2.58 ms | 87.40 MiB |
| 10 | 10 | 0 | 5,182.15 | 1.57 ms | 1.51 ms | 1.86 ms | 1.86 ms | 1.86 ms | 87.60 MiB |
| 25 | 25 | 0 | 5,901.65 | 3.42 ms | 3.45 ms | 4.14 ms | 4.17 ms | 4.17 ms | 87.82 MiB |
| 50 | 50 | 0 | 7,347.54 | 4.48 ms | 4.09 ms | 6.63 ms | 6.74 ms | 6.74 ms | 88.37 MiB |

All responses were HTTP 200. The sub-7 ms batches were shorter than the workstation's process CPU accounting resolution, so CPU delta reported `0`; that is not a zero-CPU claim. These loopback liveness results are a regression reference, not production capacity evidence.

## Protective limiter result

A separate sustained run used 20 requests per user. The first 5-user batch returned 100/100 HTTP 200. With the same IP and fixed window, only 15 of the next 200 requests succeeded and 185 returned HTTP 429; subsequent 25- and 50-user batches were entirely HTTP 429. This confirms the configured per-partition global limiter caps the workload. Those contaminated batches are intentionally excluded from the latency comparison above.

## Result classification

- Local liveness concurrency: measured as above; 90/90 measured requests succeeded after five warm-ups.
- Database-backed API latency, pool use, SQL plans, lock contention: blocked—no authorized isolated PostgreSQL or SQL Server target is configured.
- AI worker throughput with mock provider: functional durability/polling/retry/cancellation tests exist; queue latency and resource throughput measurement is blocked by the same isolated database prerequisite.
- External AI/OCR/email/storage/payment performance: out of scope for load and disabled to prevent costs or shared-system impact.

No production capacity or optimization claim is made until before/after measurements run on the same isolated workload and environment.
