#!/usr/bin/env bash
set -euo pipefail

[[ "${GITHUB_ACTIONS:-}" == true && "${1:-}" =~ ^[a-f0-9]{64}$ ]]
container="$1"
work="$(mktemp -d "${RUNNER_TEMP:?}/reqviora-https.XXXXXX")"
database="reqviora_acceptance_$(openssl rand -hex 12)"
server_pid=''
cleanup() {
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
psql --dbname="$database" --set=ON_ERROR_STOP=1 --file="$work/review.sql" --file="$work/clarifications.sql"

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
echo "Isolated PostgreSQL HTTPS acceptance passed (live=$live ready=$ready admin=$is_unauthorized cors=$preflight)."
