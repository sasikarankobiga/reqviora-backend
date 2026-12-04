#!/usr/bin/env bash
set -euo pipefail
name="reqviora-clamav-ci-$$"
fixture="$(mktemp -d)"
cleanup() {
  docker rm -f "$name" >/dev/null 2>&1 || true
  rm -rf "$fixture"
}
trap cleanup EXIT
# Same image family as Compose; loopback-only TCP port, no external/customer data.
docker run -d --name "$name" -p 127.0.0.1::3310 \
  --security-opt no-new-privileges:true clamav/clamav:1.4 >/dev/null
port="$(docker port "$name" 3310/tcp | sed -n 's/^127\.0\.0\.1://p')"
export REQVIORA_TEST_CLAMAV_PORT="$port"
python3 - "$port" <<'PY'
import socket, sys, time
port = int(sys.argv[1])
deadline = time.monotonic() + 240
while time.monotonic() < deadline:
    try:
        with socket.create_connection(("127.0.0.1", port), timeout=2) as sock:
            sock.sendall(b"zPING\x00")
            data = bytearray()
            while len(data) < 32 and not data.endswith(b"\x00"):
                chunk = sock.recv(32)
                if not chunk:
                    break
                data.extend(chunk)
            if data == b"PONG\x00":
                print("Isolated ClamAV daemon ready.")
                break
    except OSError:
        pass
    time.sleep(2)
else:
    raise SystemExit("Isolated ClamAV daemon did not become ready.")
PY
REQVIORA_LIVE_PROVIDER=clamav-local \
dotnet test tests/Reqviora.Infrastructure.Tests/Reqviora.Infrastructure.Tests.csproj \
  --configuration Release --no-build --no-restore \
  --filter "FullyQualifiedName=Reqviora.Infrastructure.Tests.ClamAvFileThreatScannerTests.Real_local_clamav_distinguishes_clean_and_standard_test_file" \
  --logger "trx;LogFileName=local-clamav.trx" --results-directory "$fixture"
python3 - "$fixture/local-clamav.trx" <<'PY'
import sys, xml.etree.ElementTree as ET
results = [n for n in ET.parse(sys.argv[1]).getroot().iter() if n.tag.split("}")[-1] == "UnitTestResult"]
if len(results) != 1 or results[0].get("outcome") != "Passed":
    raise SystemExit("Real local ClamAV acceptance must execute and pass.")
print("Production .NET antivirus adapter: clean and EICAR synthetic fixtures passed.")
PY
