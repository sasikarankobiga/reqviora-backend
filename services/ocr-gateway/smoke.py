"""CI-only HTTPS contract and OCR smoke. No real data or credentials."""
import json
import os
import ssl
import urllib.error
import urllib.request
from pathlib import Path

url = "https://127.0.0.1:8443/recognize"
context = ssl.create_default_context(cafile=os.environ["OCR_TLS_CERT_FILE"])
token = os.environ["OCR_GATEWAY_TOKEN"]
boundary = "reqviora-ci-fixture-boundary"
pdf = Path(os.environ["OCR_TEST_PDF"]).read_bytes()


def request(data, key):
    body = b""
    for name, value in (("provider", b"HttpGateway"), ("model", b"document-ocr")):
        body += f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n'.encode() + value + b"\r\n"
    body += (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="scan.pdf"\r\n'
             'Content-Type: application/pdf\r\n\r\n').encode() + data + f"\r\n--{boundary}--\r\n".encode()
    req = urllib.request.Request(url, data=body, headers={
        "Content-Type": "multipart/form-data; boundary=" + boundary,
        "Authorization": "Bearer " + key})
    try:
        with urllib.request.urlopen(req, context=context, timeout=110) as response:
            return response.status, json.load(response)
    except urllib.error.HTTPError as error:
        return error.code, json.load(error)


status, _ = request(pdf, "invalid-ci-token")
assert status == 401, status
status, _ = request(b"not a PDF", token)
assert status == 415, status
status, result = request(pdf, token)
assert status == 200, status
assert len(result["pages"]) == 1
assert result["pages"][0]["pageNumber"] == 1
text = result["pages"][0]["text"].lower()
assert "library" in text and "books" in text
print("Authenticated raster PDF OCR, invalid file and unauthorized request passed.")
