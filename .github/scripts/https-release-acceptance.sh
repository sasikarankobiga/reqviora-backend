#!/usr/bin/env bash
set -euo pipefail

[[ "${GITHUB_ACTIONS:-}" == true && "${1:-}" =~ ^[a-f0-9]{64}$ ]]
container="$1"
work="$(mktemp -d "${RUNNER_TEMP:?}/reqviora-https.XXXXXX")"
database="reqviora_acceptance_$(openssl rand -hex 12)"
server_pid=''
second_pid=''
cleanup() {
  if [[ -n "$second_pid" ]]; then
    kill "$second_pid" 2>/dev/null || true
    wait "$second_pid" 2>/dev/null || true
  fi
  if [[ -n "$server_pid" ]]; then
    kill "$server_pid" 2>/dev/null || true
    wait "$server_pid" 2>/dev/null || true
  fi
}
trap cleanup EXIT

# Use only this run's loopback PostgreSQL service and a newly created database.
export PGHOST=127.0.0.1 PGPORT=5432 PGUSER=postgres PGDATABASE=postgres
PGPASSWORD="$(docker exec "$container" sh -c 'printf %s "$POSTGRES_PASSWORD"')"
export PGPASSWORD
[[ -n "$PGPASSWORD" ]]
createdb "$database"
export ASPNETCORE_ENVIRONMENT=Development
export Database__Provider=PostgreSql
export ConnectionStrings__ReqvioraDatabase="Host=$PGHOST;Port=$PGPORT;Database=$database;Username=$PGUSER;Password=$PGPASSWORD"
Jwt__Key="$(openssl rand -hex 48)"
export Jwt__Key
dotnet ef database update --configuration Release --no-build --project src/Reqviora.Infrastructure \
  --startup-project src/Reqviora.Api --context ReqvioraDbContext

cp database/reqviora_review/001_create_review_store.sql "$work/review.sql"
cp database/reqviora_review/002_create_clarifications.sql "$work/clarifications.sql"
cp database/reqviora_review/003_harden_private_schema.sql "$work/review-hardening.sql"
psql --dbname="$database" --set=ON_ERROR_STOP=1 --file="$work/review.sql" \
  --file="$work/clarifications.sql" --file="$work/review-hardening.sql"

openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj /CN=localhost \
  -addext subjectAltName=DNS:localhost -keyout "$work/localhost.key" -out "$work/localhost.crt" 2>/dev/null
fixture_password="$(openssl rand -hex 24)"
openssl pkcs12 -export -out "$work/localhost.pfx" -inkey "$work/localhost.key" \
  -in "$work/localhost.crt" -passout "pass:$fixture_password"
export ASPNETCORE_URLS=https://localhost:5266
export ASPNETCORE_Kestrel__Certificates__Default__Path="$work/localhost.pfx"
export ASPNETCORE_Kestrel__Certificates__Default__Password="$fixture_password"
export Cors__AllowedOrigins__0=https://localhost:3011
export DataProtection__KeysPath="$work/keys"
export DataProtection__CertificatePath="$work/localhost.pfx"
export DataProtection__CertificatePassword="$fixture_password"
export Storage__RootPath="$work/private-artifacts"
export RateLimiting__Mode=Database

(
  cd src/Reqviora.Api
  exec dotnet bin/Release/net10.0/Reqviora.Api.dll
) >"$work/api.log" 2>&1 &
server_pid=$!
base=https://localhost:5266
curl_flags=(--cacert "$work/localhost.crt" --silent --show-error --max-time 8)
live=000
for _ in {1..30}; do
  live="$(curl "${curl_flags[@]}" --output /dev/null --write-out '%{http_code}' "$base/health/live" 2>/dev/null || true)"
  [[ "$live" != 200 ]] || break
  kill -0 "$server_pid"
  sleep 1
done
[[ "$live" == 200 ]]
ready="$(curl "${curl_flags[@]}" --output /dev/null --write-out '%{http_code}' "$base/health/ready")"
echo "Fixture liveness=$live readiness=$ready"
[[ "$ready" == 200 ]]
is_unauthorized="$(curl "${curl_flags[@]}" --output /dev/null --write-out '%{http_code}' \
  --header 'Content-Type: application/json' --data '{"day":"2026-10-01"}' "$base/api/admin/storage/orphans/inspect/page")"
[[ "$is_unauthorized" == 401 ]]
preflight="$(curl "${curl_flags[@]}" --request OPTIONS --output /dev/null --dump-header "$work/cors.txt" --write-out '%{http_code}' \
  --header 'Origin: https://localhost:3011' --header 'Access-Control-Request-Method: POST' \
  --header 'Access-Control-Request-Headers: content-type,x-csrf-token' "$base/api/auth/browser/refresh")"
[[ "$preflight" == 204 ]]
grep -qiE '^access-control-allow-origin: https://localhost:3011[[:space:]]*$' "$work/cors.txt"
grep -qiE '^access-control-allow-credentials: true[[:space:]]*$' "$work/cors.txt"
# An unlisted HTTPS origin or a different port must not receive CORS grants.
for denied_origin in https://untrusted.example.test https://localhost:3012; do
  curl "${curl_flags[@]}" --request OPTIONS --output /dev/null --dump-header "$work/cors-denied.txt" \
    --header "Origin: $denied_origin" --header 'Access-Control-Request-Method: POST' \
    --header 'Access-Control-Request-Headers: content-type,x-csrf-token' "$base/api/auth/browser/refresh"
  if grep -qiE '^access-control-allow-(origin|credentials):' "$work/cors-denied.txt"; then
    echo "Unexpected CORS grant to an unlisted origin." >&2
    exit 1
  fi
done
echo "Exact-origin HTTPS preflight checks passed."
echo "Isolated PostgreSQL HTTPS acceptance passed (live=$live ready=$ready admin=$is_unauthorized cors=$preflight)."
python3 tools/operations/health_probe.py "$base" --ca-file "$work/localhost.crt"


# A second real Kestrel process shares this run's disposable database.
(
  cd src/Reqviora.Api
  export ASPNETCORE_URLS=https://localhost:5267
  exec dotnet bin/Release/net10.0/Reqviora.Api.dll
) >"$work/api-second.log" 2>&1 &
second_pid=$!
second=https://localhost:5267
second_live=000
for _ in {1..30}; do
  second_live="$(curl --cacert "$work/localhost.crt" --silent --max-time 8 --output /dev/null --write-out '%{http_code}' "$second/health/live" 2>/dev/null || true)"
  [[ "$second_live" != 200 ]] || break
  kill -0 "$second_pid"
  sleep 1
done
[[ "$second_live" == 200 ]]
[[ "$(curl --cacert "$work/localhost.crt" --silent --max-time 8 --output /dev/null --write-out '%{http_code}' "$second/health/ready")" == 200 ]]

# Bounded native PostgreSQL readiness concurrency sample; no user/provider operations.
# The trusted fixture CA is used for both processes. Do not infer production capacity.
python3 - "$work/localhost.crt" <<'PY'
import concurrent.futures
import json
import math
import ssl
import sys
import time
from urllib.request import urlopen

context = ssl.create_default_context(cafile=sys.argv[1])
origins = ("https://localhost:5266", "https://localhost:5267")

def sample(index):
    start = time.perf_counter()
    with urlopen(origins[index % 2] + "/health/ready", context=context, timeout=8) as response:
        response.read(65536)
        if response.status != 200:
            raise RuntimeError("Native database readiness failed")
    return (time.perf_counter() - start) * 1000

for concurrency in (4, 8):
    count = concurrency * 2
    with concurrent.futures.ThreadPoolExecutor(max_workers=concurrency) as pool:
        values = sorted(pool.map(sample, range(count)))
    print(json.dumps({"fixture": "native-postgresql-https-readiness", "concurrency": concurrency,
                      "requests": count, "successes": len(values),
                      "p50_ms": round(values[math.ceil(count * 0.5) - 1], 2),
                      "p95_ms": round(values[math.ceil(count * 0.95) - 1], 2),
                      "max_ms": round(values[-1], 2)}))
PY

# Fresh database-clock window avoids any budget consumed by earlier checks.
REQVIORA_ACCEPTANCE_DB="$database" python3 - "$work/localhost.crt" <<'PY'
import concurrent.futures
import os
import ssl
import subprocess
import sys
import time
from urllib.error import HTTPError
from urllib.request import Request, urlopen

context = ssl.create_default_context(cafile=sys.argv[1])
origins = ("https://localhost:5266", "https://localhost:5267")

def db_seconds():
    return int(subprocess.check_output(
        ["psql", "--dbname", os.environ["REQVIORA_ACCEPTANCE_DB"], "-At", "-c",
         "SELECT floor(extract(epoch from clock_timestamp()))::bigint"],
        text=True, timeout=5).strip())

def malformed(index):
    req = Request(origins[index % 2] + "/api/auth/login/challenge", data=b"{",
                  headers={"Content-Type": "application/json"}, method="POST")
    try:
        with urlopen(req, context=context, timeout=8) as response:
            return response.status, None
    except HTTPError as error:
        with error:
            return error.code, error.headers.get("Retry-After")

start = db_seconds()
for _ in range(70):
    now = db_seconds()
    if now // 60 > start // 60 and now % 60 <= 25:
        break
    time.sleep(1)
else:
    raise SystemExit("Could not enter a fresh database rate-limit window")
window = now // 60
with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
    results = list(pool.map(malformed, range(16)))
if db_seconds() // 60 != window:
    raise SystemExit("Fixture crossed its database rate-limit window")
allowed = sum(status == 400 for status, _ in results)
rejected = [retry for status, retry in results if status == 429]
if allowed != 10 or len(rejected) != 6 or any(
        retry is None or not retry.isdigit() or not 1 <= int(retry) <= 60
        for retry in rejected):
    raise SystemExit("Shared authentication admission or Retry-After did not match")
for origin in origins:
    with urlopen(origin + "/health/live", context=context, timeout=8) as response:
        if response.status != 200:
            raise SystemExit("Liveness did not survive the shared budget")
print("Two independent HTTPS API processes: 10 admitted malformed requests, 6 shared 429 rejections; liveness remains healthy.")
PY
