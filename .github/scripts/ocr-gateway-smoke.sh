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
sudo apt-get install -y -qq python3-pil fonts-dejavu-core
export OCR_TLS_CERT_FILE="$fixture/tls.crt"
export OCR_TEST_PDF="$fixture/scan.pdf"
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
