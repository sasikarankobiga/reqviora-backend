# Database configuration

REQVIORA uses EF Core 10 with PostgreSQL/Npgsql by default and a SQL Server provider for compatibility tests/deployments. The configured Supabase database must never be embedded in tracked JSON or command history.

## Required settings

Set secrets through user secrets, environment variables, or an approved secret manager:

```powershell
$env:Database__Provider = 'PostgreSql'
$env:ConnectionStrings__ReqvioraDatabase = '<secret connection string>'
```

Tracked `appsettings.json` leaves `ConnectionStrings:ReqvioraDatabase` empty, and startup fails when it is missing. Do not use `.env` or source-controlled JSON for real values.

## Supabase connection choice

For this long-running local ASP.NET backend:

- Prefer the direct connection when the host has compatible IP connectivity.
- Use the Supabase session pooler when the local network is IPv4-only.
- Do not use the transaction-mode pooler for EF migrations, backup/restore, or workflows that rely on one explicit transaction.
- Obtain host, port, and username from the Supabase Dashboard's **Connect** panel; do not construct the pooler host manually.

Supabase's current connection guidance is at <https://supabase.com/docs/guides/database/connecting-to-postgres>.

## TLS, pooling, and timeouts

Recommended production properties, with values approved for the selected project and deployment:

```text
Host=<dashboard host>;Port=<dashboard port>;Database=postgres;Username=<dashboard user>;Password=<secret>;
SSL Mode=VerifyFull;Root Certificate=<absolute CA path>;Trust Server Certificate=false;
Pooling=true;Minimum Pool Size=0;Maximum Pool Size=<approved limit>;
Timeout=15;Command Timeout=30;Application Name=REQVIORA;Include Error Detail=false;Log Parameters=false
```

- `VerifyFull` both encrypts and validates the certificate and host. Download the project's CA certificate and explicitly configure it. If an isolated development environment temporarily uses `SSL Mode=Require`, record that it encrypts but does not provide full server identity verification.
- Npgsql pooling is enabled by default. Set an application maximum that fits the Supabase plan and any server-side pooler; do not multiply an excessive default across many instances.
- Keep `Include Error Detail=false` and `Log Parameters=false` so provider errors and SQL parameters do not leak sensitive data.
- Enable Supabase SSL enforcement only after all authorized clients are configured; it terminates non-TLS connections immediately.

Npgsql parameter definitions are at <https://www.npgsql.org/doc/connection-string-parameters.html>.

## Reliability behavior

- Readiness checks the EF context and requirement-review schema.
- Transient `DbException` responses are converted to a generic HTTP 503 without provider details.
- Business-critical workflows use transactions, optimistic concurrency, unique constraints, idempotency keys, or single-use state transitions.
- EF automatic retry is not globally enabled. The backend contains many explicit transactions; a retrying execution strategy must wrap an entire idempotent transaction, not replay individual commands. Review each transaction before adding retries.
- Connection pooling provides new physical connections after broken pooled connections are discarded; readiness exposes sustained connectivity loss.

## Safe local verification

Use an explicitly disposable database, never the existing shared/production Supabase project:

```powershell
$env:REQVIORA_TEST_POSTGRES = '<disposable PostgreSQL connection>'
$env:REQVIORA_REVIEW_PG = '<disposable PostgreSQL connection>'
dotnet test tests/Reqviora.Infrastructure.Tests/Reqviora.Infrastructure.Tests.csproj
dotnet run --project tests/Reqviora.Review.PgSmokeTests
```

Do not print the variables. Remove the disposable database after tests according to the environment owner's policy.
