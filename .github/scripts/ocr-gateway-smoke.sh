#!/usr/bin/env bash
set -euo pipefail
fixture="$(mktemp -d)"
name="reqviora-ocr-ci-$$"
cleanup() {
  docker rm -f "$name" >/dev/null 2>&1 || true
  rm -rf "$fixture"
}
trap cleanup EXIT
sudo apt-get update -qq
sudo apt-get install -y -qq python3-pil fonts-dejavu-core fonts-noto-core
export OCR_TLS_CERT_FILE="$fixture/tls.crt"
export OCR_TEST_PDF="$fixture/scan.pdf"
export OCR_TEST_TAMIL_PDF="$fixture/tamil.pdf"
export OCR_GATEWAY_TOKEN="$(openssl rand -hex 32)"
echo "::add-mask::$OCR_GATEWAY_TOKEN"
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj /CN=localhost \
  -addext "subjectAltName=IP:127.0.0.1" -keyout "$fixture/tls.key" -out "$OCR_TLS_CERT_FILE" >/dev/null 2>&1
# Ephemeral test key only; container runs as an unprivileged uid.
chmod 644 "$fixture/tls.key" "$OCR_TLS_CERT_FILE"
chmod 755 "$fixture"
/usr/bin/python3 - <<'PY'
import os
from PIL import Image, ImageDraw, ImageFont
image = Image.new("RGB", (1600, 600), "white")
font = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 78)
ImageDraw.Draw(image).text((80, 100), "Library books", font=font, fill="black")
image.save(os.environ["OCR_TEST_PDF"], "PDF", resolution=150)
# Raster-only Tamil fixture; use complex-script shaping, not disconnected glyphs.
from PIL import features
assert features.check("raqm"), "Tamil fixture requires RAQM shaping"
tamil = Image.new("RGB", (1600, 600), "white")
tamil_font = ImageFont.truetype("/usr/share/fonts/truetype/noto/NotoSansTamil-Regular.ttf", 90, layout_engine=ImageFont.Layout.RAQM)
ImageDraw.Draw(tamil).text((80, 100), "தமிழ் மொழி\nவணக்கம் தமிழ்", font=tamil_font, fill="black", language="ta")
tamil.save(os.environ["OCR_TEST_TAMIL_PDF"], "PDF", resolution=150)
PY
docker build -t reqviora-ocr-gateway:ci services/ocr-gateway
docker run -d --name "$name" -p 127.0.0.1:8443:8443 \
  --read-only --tmpfs /tmp:size=128m,mode=1777 --cap-drop ALL \
  --security-opt no-new-privileges --memory 512m --cpus 1 --pids-limit 64 \
  -e OCR_GATEWAY_TOKEN -e OCR_TLS_CERT=/run/ocr/tls.crt -e OCR_TLS_KEY=/run/ocr/tls.key \
  -v "$fixture/tls.crt:/run/ocr/tls.crt:ro" -v "$fixture/tls.key:/run/ocr/tls.key:ro" \
  reqviora-ocr-gateway:ci >/dev/null
for i in $(seq 1 30); do
  if curl -fsS --cacert "$OCR_TLS_CERT_FILE" https://127.0.0.1:8443/health/live >/dev/null; then break; fi
  sleep 1
done
python3 services/ocr-gateway/smoke.py
docker exec "$name" tesseract --list-langs | grep -x tam

# Verify the production .NET adapter, not only the Python HTTP probe.
# On Linux the process-specific OpenSSL CA file augments certificate trust for this
# isolated test; do not disable verification or install the temporary CA globally.
cat /etc/ssl/certs/ca-certificates.crt "$OCR_TLS_CERT_FILE" > "$fixture/test-ca-bundle.crt"
SSL_CERT_FILE="$fixture/test-ca-bundle.crt" \
REQVIORA_LIVE_PROVIDER=ocr \
REQVIORA_LOCAL_OCR_FIXTURE=1 \
REQVIORA_FIXTURE_DIR="$fixture" \
OCR_ENDPOINT=https://127.0.0.1:8443/recognize \
OCR_PROVIDER=HttpGateway OCR_MODEL=document-ocr OCR_API_KEY="$OCR_GATEWAY_TOKEN" \
dotnet test tests/Reqviora.Infrastructure.Tests/Reqviora.Infrastructure.Tests.csproj \
  --configuration Release --no-build --no-restore \
  --filter "FullyQualifiedName=Reqviora.Infrastructure.Tests.LiveInputProviderAcceptanceTests.Ocr_recognizes_synthetic_scanned_pdf" \
  --logger "trx;LogFileName=local-ocr.trx" --results-directory "$fixture/results"
python3 - "$fixture/results/local-ocr.trx" <<'PY'
import sys, xml.etree.ElementTree as ET
results = [n for n in ET.parse(sys.argv[1]).getroot().iter() if n.tag.split("}")[-1] == "UnitTestResult"]
assert len(results) == 1 and results[0].get("outcome") == "Passed", "Local adapter test must execute and pass"
print("Production .NET OCR adapter: English and Tamil synthetic evidence checks passed.")
PY
