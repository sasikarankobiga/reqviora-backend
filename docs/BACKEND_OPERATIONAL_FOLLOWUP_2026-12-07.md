# Backend operational follow-up — 2026-12-07

Scope: backend only. Baseline cdfd2648 passed CI, including official MCP SDK fixture, native database, restore, HTTPS, OCR gateway, SMTP and ClamAV checks (run 47758249819).

## BE-09 — Backup and restore
Commit 9b8aadb7 restricts the PostgreSQL fixture drill to the disposable Actions loopback service. A random restore database is cleaned up only after successful creation; restored review fixture row counts are compared with the source in addition to checksum and schema checks. Hosted backups, PITR and production rollback still require independent staging evidence.

## BE-12 — Monitoring
Run an external read-only health probe from an approved monitoring runner:

    python3 tools/operations/health_probe.py https://api.example.com

It verifies TLS, rejects redirects and generic or degraded 200 responses, reports JSON with status and latency, and exits 1 when either endpoint is unhealthy (2 for configuration error). For isolated CI, a trusted fixture CA is supplied via --ca-file. Local fixture HTTP requires explicit opt-in. Never pass credentials or customer data. This tool is not a monitoring service and does not send alerts.

Suggested starting alert rules, subject to owner approval:
- Readiness unhealthy for 3 consecutive 60-second checks: notify service owner; liveness failure: investigate process or host.
- Sustained 5xx rate, p95 latency and 429s: collect built-in ASP.NET Core HTTP metrics; determine thresholds after measuring staging workloads.
- AI queue expired leases, provider errors, SMTP, antivirus and backup failures: alert via authorized administrator telemetry or sanitized platform logs.
- Monitor certificate expiry and backup age; configure confirmed recipients and test synthetic alert and recovery delivery.

No request bodies, JWTs, OTPs, storage URLs, document content or user identifiers should appear as metric labels.

## BE-13 and BE-14 — deployment and security
Production CORS origins now reject paths, query strings, fragments and noncanonical origin values instead of silently misconfiguring browser access. Exception middleware does not attempt a problem response on canceled requests or rewrite responses whose headers have already started. Regression tests are included. API routes, billing flags, destructive deletion settings and production configuration values are unchanged.

## Remaining external gates
Authorized live voice, hosted OCR, real SMTP delivery, private staging storage, hosted DB TLS/RLS, exact-release Gemini/Stitch revalidation, real approved-project MCP access, production-like workloads, backup/restore/rollback, deployed antivirus, monitoring alert delivery, hosting, owner/legal retention/deletion decisions and independent release/security approval. Do not count isolated fixtures as hosted acceptance. New tests require exact-head CI verification.
