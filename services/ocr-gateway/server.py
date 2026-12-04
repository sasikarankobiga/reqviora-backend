"""Private TLS-only OCR gateway for authorized PDF inputs."""
import hmac
import json
import os
import re
import ssl
import subprocess
import tempfile
import time
from email import policy
from email.parser import BytesParser
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path

MAX_FILE = 25_000_000
MAX_BODY = MAX_FILE + 65536
MAX_PAGES = 20
MAX_TEXT = 100_000


class Rejected(Exception):
    def __init__(self, status, code):
        self.status, self.code = status, code


def run(args, deadline):
    remaining = deadline - time.monotonic()
    if remaining <= 0:
        raise Rejected(422, "processing_limit")
    try:
        result = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                                stderr=subprocess.DEVNULL, timeout=min(remaining, 25),
                                check=True, env={"PATH": "/usr/bin:/bin", "OMP_THREAD_LIMIT": "1", "LC_ALL": "C.UTF-8"})
        return result.stdout.decode("utf-8", errors="replace")
    except subprocess.TimeoutExpired:
        raise Rejected(422, "processing_limit") from None
    except subprocess.CalledProcessError:
        raise Rejected(422, "invalid_or_unreadable_pdf") from None


def recognize(data):
    if len(data) > MAX_FILE:
        raise Rejected(413, "file_too_large")
    if not data.startswith(b"%PDF-"):
        raise Rejected(415, "pdf_required")
    deadline = time.monotonic() + 90
    with tempfile.TemporaryDirectory(prefix="reqviora-ocr-") as directory:
        root = Path(directory)
        pdf = root / "source.pdf"
        pdf.write_bytes(data)
        info = run(["pdfinfo", str(pdf)], deadline)
        match = re.search(r"^Pages:\s+(\d+)\s*$", info, re.M)
        if not match or not 1 <= int(match[1]) <= MAX_PAGES:
            raise Rejected(422, "page_limit")
        if re.search(r"^Encrypted:\s+yes", info, re.M):
            raise Rejected(422, "encrypted_pdf")
        pages, warnings = [], []
        total = 0
        for number in range(1, int(match[1]) + 1):
            image = root / "page.png"
            run(["pdftoppm", "-f", str(number), "-l", str(number), "-scale-to", "2200",
                 "-png", "-singlefile", str(pdf), str(root / "page")], deadline)
            text = run(["tesseract", str(image), "stdout", "-l", "eng+tam", "--psm", "3"], deadline).strip()
            image.unlink(missing_ok=True)
            if not text:
                warnings.append(f"No text on page {number}.")
                continue
            total += len(text.encode("utf-16-le")) // 2
            if total > MAX_TEXT:
                raise Rejected(422, "text_limit")
            pages.append({"pageNumber": number, "text": text})
        return {"pages": pages, "warnings": warnings}


def extract(content_type, body):
    if not content_type.lower().startswith("multipart/form-data;") or "\r" in content_type or "\n" in content_type:
        raise Rejected(415, "multipart_required")
    message = BytesParser(policy=policy.default).parsebytes(
        b"Content-Type: " + content_type.encode("ascii") + b"\r\nMIME-Version: 1.0\r\n\r\n" + body)
    if not message.is_multipart() or message.defects:
        raise Rejected(400, "invalid_multipart")
    fields = {}
    for part in message.iter_parts():
        name = part.get_param("name", header="content-disposition")
        if (name not in ("file", "provider", "model") or name in fields
                or part.is_multipart() or part.defects):
            raise Rejected(400, "invalid_fields")
        value = part.get_payload(decode=True)
        if value is None:
            raise Rejected(400, "invalid_fields")
        if name == "file" and part.get_content_type() != "application/pdf":
            raise Rejected(415, "pdf_required")
        fields[name] = value
    if set(fields) != {"file", "provider", "model"}:
        raise Rejected(400, "missing_fields")
    if fields["provider"] != b"HttpGateway" or fields["model"] != b"document-ocr":
        raise Rejected(400, "unsupported_model")
    return fields["file"]


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass  # No filenames, bodies, headers or access tokens in logs.

    def reply(self, status, body):
        payload = json.dumps(body, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("Connection", "close")
        self.end_headers()
        self.close_connection = True
        self.wfile.write(payload)

    def do_GET(self):
        if self.path == "/health/live":
            self.reply(200, {"status": "ok"})
        else:
            self.reply(404, {"error": "not_found"})

    def do_POST(self):
        try:
            if self.path != "/recognize":
                raise Rejected(404, "not_found")
            auth = self.headers.get("Authorization", "")
            if not hmac.compare_digest(auth.encode(), b"Bearer " + self.server.token):
                raise Rejected(401, "unauthorized")
            lengths = self.headers.get_all("Content-Length", [])
            if self.headers.get("Transfer-Encoding") or len(lengths) != 1 or not lengths[0].isdigit():
                raise Rejected(400, "content_length_required")
            length = int(lengths[0])
            if not 0 < length <= MAX_BODY:
                raise Rejected(413, "request_too_large")
            end = time.monotonic() + 30
            chunks = bytearray()
            while len(chunks) < length:
                if time.monotonic() >= end:
                    raise Rejected(408, "upload_timeout")
                chunk = self.rfile.read1(min(65536, length - len(chunks)))
                if not chunk:
                    raise Rejected(400, "incomplete_body")
                chunks.extend(chunk)
            data = extract(self.headers.get("Content-Type", ""), bytes(chunks))
            self.reply(200, recognize(data))
        except Rejected as error:
            self.reply(error.status, {"error": error.code})
        except (ValueError, UnicodeError, OverflowError):
            self.reply(400, {"error": "invalid_request"})
        except TimeoutError:
            self.reply(408, {"error": "upload_timeout"})
        except (BrokenPipeError, ConnectionResetError):
            pass
        except Exception:
            self.reply(500, {"error": "processing_failed"})


class TlsServer(HTTPServer):
    def get_request(self):
        connection, address = super().get_request()
        try:
            connection.settimeout(10)
            return self.context.wrap_socket(connection, server_side=True), address
        except Exception:
            connection.close()
            raise

    def handle_error(self, request, client_address):
        pass  # Avoid exception details containing request data.


def main():
    token = os.environ.get("OCR_GATEWAY_TOKEN", "").encode()
    if len(token) < 32:
        raise SystemExit("Configure an OCR gateway token of at least 32 bytes.")
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.minimum_version = ssl.TLSVersion.TLSv1_2
    context.load_cert_chain(os.environ["OCR_TLS_CERT"], os.environ["OCR_TLS_KEY"])
    server = TlsServer(("0.0.0.0", 8443), Handler)
    server.context, server.token = context, token
    server.serve_forever()


if __name__ == "__main__":
    main()
