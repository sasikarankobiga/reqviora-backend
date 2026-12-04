#!/usr/bin/env bash
set -euo pipefail
[[ "$GITHUB_ACTIONS" == true ]]
umask 077
fixture="$(mktemp -d)"
pid=''
cleanup() {
  if [[ -n "$pid" ]]; then kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; fi
  rm -rf "$fixture"
}
trap cleanup EXIT
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj /CN=localhost \
  -addext "subjectAltName=DNS:localhost" \
  -keyout "$fixture/smtp.key" -out "$fixture/smtp.crt" >/dev/null 2>&1
cat /etc/ssl/certs/ca-certificates.crt "$fixture/smtp.crt" > "$fixture/test-ca-bundle.crt"
python3 .github/scripts/local-smtp-fixture.py "$fixture" &
pid=$!
for i in $(seq 1 30); do
  [[ ! -s "$fixture/port" ]] || break
  kill -0 "$pid"
  sleep 1
done
[[ -s "$fixture/port" ]]
SSL_CERT_FILE="$fixture/test-ca-bundle.crt" \
REQVIORA_LOCAL_SMTP_ACCEPTANCE=1 \
REQVIORA_TEST_SMTP_PORT="$(cat "$fixture/port")" \
REQVIORA_TEST_SMTP_DIRECTORY="$fixture" \
dotnet test tests/Reqviora.Api.IntegrationTests/Reqviora.Api.IntegrationTests.csproj \
  --configuration Release --no-build --no-restore \
  --filter "FullyQualifiedName=Reqviora.Api.IntegrationTests.AccountSecurityEndpointsTests.Real_tls_smtp_delivers_verification_and_single_use_login_otp" \
  --logger "trx;LogFileName=local-smtp.trx" --results-directory "$fixture"
python3 - "$fixture/local-smtp.trx" <<'PY'
import sys, xml.etree.ElementTree as ET
results = [n for n in ET.parse(sys.argv[1]).getroot().iter() if n.tag.split("}")[-1] == "UnitTestResult"]
if len(results) != 1 or results[0].get("outcome") != "Passed":
    raise SystemExit("Isolated SMTP acceptance must execute and pass.")
print("Real STARTTLS transport, registration verification and single-use OTP fixture passed.")
PY
