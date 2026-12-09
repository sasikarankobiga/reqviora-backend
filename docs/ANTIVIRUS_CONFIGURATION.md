# Antivirus configuration

REQVIORA scans buffered file content with ClamAV's clamd INSTREAM protocol before saving through either the local or Supabase storage provider. Infected files are rejected. If antivirus is required and scanning is unavailable, storage fails closed. Do not disable this control to work around an unavailable scanner.

## Deployment topologies

Choose one topology on an authorized Docker-capable machine.

- Containerized API: the root docker-compose.yml includes ClamAV, service health dependency, and a persistent signature volume. The API connects to clamav:3310 on the compose network. No scanner port is published on the host. Keep the default port unless the daemon itself is configured to listen on a different port.
- Host-based API: from the repository root, start only the standalone scanner with:

```sh
docker compose -f services/clamav/compose.yml up -d
```

  This binds TCP port 3310 to host loopback only. Do not expose the unauthenticated clamd protocol to the public internet or an untrusted network. Configure the host API through its approved environment or local configuration:

```text
Storage__RequireAntivirus=true
Storage__ClamAvHost=127.0.0.1
Storage__ClamAvPort=3310
Storage__AntivirusMaxAttempts=2
Storage__AntivirusRetryDelayMilliseconds=250
Storage__AntivirusTimeoutSeconds=10
```

Do not start the root application stack merely to install the standalone scanner; the root stack also contains PostgreSQL and the API. When using the root stack, the equivalent resilience overrides are STORAGE__ANTIVIRUSMAXATTEMPTS, STORAGE__ANTIVIRUSRETRYDELAYMILLISECONDS and STORAGE__ANTIVIRUSTIMEOUTSECONDS. Defaults are unchanged.

## Operations and limitations

Both compose definitions preserve the signature database at /var/lib/clamav using a named volume. Keep FreshClam enabled and allow approved outbound signature updates. Do not delete the volume during routine container replacement. Allocate adequate memory for database reloads. Review the installed engine version, current signature freshness, scan stream limits relative to Storage:MaxFileBytes, and resource capacity before activation. The image family remains the existing 1.4 series; no engine upgrade is assumed.

The API TCP readiness probe is connectivity evidence only; it does not establish signature freshness or successful scanning. A deployment must separately establish daemon health, signature updates, clean-file acceptance and infected/unavailable rejection. The existing smoke script is .github/scripts/clamav-adapter-smoke.sh; do not run it against an unapproved production target.

Source and compose configuration were prepared on 09 December 2026. Installation, activation, build, runtime checks and acceptance were not performed in this change. No production security policy or existing database was changed.

Reference: https://docs.clamav.net/manual/Installing/Docker.html
