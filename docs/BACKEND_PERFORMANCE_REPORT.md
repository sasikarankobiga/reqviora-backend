# Backend performance report

Evidence date: 2026-12-05 (Asia/Colombo)
Scope: local HTTP smoke/load measurement, not a production capacity certification

The reproducible harness and current 5/10/25/50-user evidence are in [BACKEND_PERFORMANCE_BASELINE.md](BACKEND_PERFORMANCE_BASELINE.md) and [BACKEND_PERFORMANCE_RESULTS.md](BACKEND_PERFORMANCE_RESULTS.md).

## Test environment

- CPU: 12th Gen Intel Core i3-12100, 4 cores / 8 logical processors
- Memory: 15.79 GiB
- Runtime: .NET/ASP.NET Core 10.0.15, Release build
- Host: Kestrel on `http://127.0.0.1:5266`
- Database: deliberately unreachable local PostgreSQL endpoint (`127.0.0.1:1`)
- Background workers: disabled with the Development-only diagnostic switch
- AI, OCR, SMTP, storage-provider and payment network calls: disabled/not configured

The database endpoint was deliberately invalid so the run could verify honest readiness behavior without reading or writing any shared data. This means the results characterize process startup, middleware, liveness and OpenAPI delivery; they do not characterize database-backed API latency.

## Runtime acceptance

| Probe | Result |
| --- | --- |
| `GET /health/live` | HTTP 200, `Healthy` |
| `GET /health/ready` | HTTP 503, `Unhealthy`, as expected with the database unavailable |
| `GET /swagger/v1/swagger.json` | HTTP 200, 423,073 bytes |
| OpenAPI inventory | 204 paths, 224 HTTP operations |

The application started successfully from the Release output and stopped after the probe. No live provider was contacted.

## Measurements

### Liveness within the configured request budget

After five warm-up requests, 100 requests were sent with concurrency 16:

| Metric | Result |
| --- | ---: |
| Successful requests | 100 / 100 |
| Errors | 0 |
| Elapsed | 0.0252 s |
| Throughput | 3,966.55 requests/s |
| Mean | 2.72 ms |
| p50 | 0.68 ms |
| p95 | 16.30 ms |
| p99 | 16.63 ms |
| Max | 17.36 ms |
| Server CPU consumed | 0.141 s |
| Working set after run | 87.08 MiB |

This is a short loopback micro-benchmark; the very small elapsed time makes it sensitive to scheduler and workstation noise. It is useful as a regression reference, not as an external-service SLO.

### OpenAPI document delivery

After ten warm-up requests, 300 Development-only Swagger JSON requests were sent with concurrency 8:

| Metric | Result |
| --- | ---: |
| Successful requests | 300 / 300 |
| Errors | 0 |
| Elapsed | 3.8679 s |
| Throughput | 77.56 requests/s |
| Mean | 102.60 ms |
| p50 | 101.37 ms |
| p95 | 122.77 ms |
| p99 | 131.57 ms |
| Max | 140.98 ms |

Swagger middleware is Development-only and is not a production API workload. The response is approximately 423 KiB, so this run also exercises repeated large-response serialization/delivery.

### Rate-limit behavior

An additional burst intentionally exceeded the global fixed-window policy. Requests inside the available 120-per-minute partition budget succeeded and subsequent liveness requests returned HTTP 429. This is expected protective behavior, not an availability error. The `Retry-After` response is produced when limiter metadata is available.

## Conclusions and remaining acceptance

- Process startup, liveness, OpenAPI generation, security/rate-limit middleware and unhealthy readiness behavior passed locally.
- No memory-growth conclusion can be made from this short run. The observed peak during the combined liveness/OpenAPI stress process was 268.22 MiB; large OpenAPI responses accounted for most of that temporary workload.
- Database-backed endpoint latency, connection-pool behavior, migration time, provider latency, OCR throughput, SMTP, object storage, ClamAV and payment callbacks require an approved disposable environment and credentials.
- Before production, run sustained mixed-workload tests with realistic authenticated users, a migrated database, production-like TLS/proxy settings, telemetry, soak duration, and agreed SLO/error-budget thresholds.
