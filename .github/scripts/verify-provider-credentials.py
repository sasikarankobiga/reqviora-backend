"""Manual, non-mutating credential probes. Never print secrets or response bodies."""
import base64
import json
import os
import re
import sys
from decimal import Decimal, InvalidOperation
from urllib.parse import urlencode
from urllib.error import HTTPError
from urllib.request import Request, HTTPRedirectHandler, build_opener

class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None

opener = build_opener(NoRedirect())

def request(url, headers, payload=None, form=False, notification=False, rpc_id=None):
    data = None if payload is None else (
        payload.encode() if form else json.dumps(payload).encode()
    )
    headers = dict(headers)
    if data is not None:
        headers["Content-Type"] = "application/x-www-form-urlencoded" if form else "application/json"
    req = Request(url, data=data, headers=headers)
    with opener.open(req, timeout=45) as response:
        session = response.headers.get("Mcp-Session-Id")
        if notification:
            return {}, session
        if response.headers.get_content_type() == "text/event-stream":
            pending = []
            total = 0
            while True:
                line = response.readline(1_000_001)
                total += len(line)
                if not line or total > 2_000_000:
                    raise ValueError("Missing bounded RPC response")
                line = line.decode("utf-8").rstrip("\r\n")
                if line.startswith("data:"):
                    pending.append(line[5:].lstrip())
                elif not line and pending:
                    item = json.loads("\n".join(pending))
                    pending.clear()
                    if isinstance(item, dict) and item.get("id") == rpc_id:
                        return item, session
        raw = response.read(2_000_001)
        if len(raw) > 2_000_000:
            raise ValueError("Response too large")
        return json.loads(raw), session

def required(name):
    value = os.environ.get(name, "").strip()
    if not value:
        raise Missing(name)
    return value

class Missing(Exception):
    pass

def gemini():
    key = required("GEMINI_API_KEY")
    model = required("GEMINI_MODEL").removeprefix("models/")
    if not re.fullmatch(r"[A-Za-z0-9._-]{1,120}", model):
        raise ValueError("Invalid model identifier")
    result, _ = request(
        "https://generativelanguage.googleapis.com/v1beta/models/" + model,
        {"x-goog-api-key": key},
    )
    if "generateContent" not in result.get("supportedGenerationMethods", []):
        raise ValueError("Model does not advertise generateContent")
    return "Model metadata accessible; generation not executed"

def stitch():
    key = required("STITCH_API_KEY")
    url = "https://stitch.googleapis.com/mcp"
    headers = {"X-Goog-Api-Key": key, "Accept": "application/json, text/event-stream"}
    version = "2025-03-26"
    reply, session = request(url, headers, {
        "jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {
            "protocolVersion": version, "capabilities": {},
            "clientInfo": {"name": "reqviora-credential-probe", "version": "1.0"}
        }
    }, rpc_id=1)
    if reply.get("id") != 1 or "error" in reply:
        raise ValueError("Initialization rejected")
    version = reply["result"]["protocolVersion"]
    if version not in ("2025-03-26", "2025-06-18", "2025-11-25"):
        raise ValueError("Unsupported protocol version")
    headers["MCP-Protocol-Version"] = version
    if session:
        headers["Mcp-Session-Id"] = session
    request(url, headers, {"jsonrpc": "2.0", "method": "notifications/initialized"}, notification=True)
    names = set()
    cursor = None
    for page in range(5):
        ident = page + 2
        reply, _ = request(url, headers, {
            "jsonrpc": "2.0", "id": ident, "method": "tools/list",
            "params": {"cursor": cursor} if cursor else {}
        }, rpc_id=ident)
        if reply.get("id") != ident or "error" in reply:
            raise ValueError("Tool discovery rejected")
        result = reply["result"]
        names.update(t["name"] for t in result["tools"])
        cursor = result.get("nextCursor")
        if not cursor:
            break
    if not {"create_project", "generate_screen_from_text"}.issubset(names):
        raise ValueError("Required Stitch tools not found")
    return "MCP authentication and tool discovery passed; no screens created"

def payhere_sandbox_token():
    app = required("PAYHERE_SANDBOX_APP_ID")
    secret = required("PAYHERE_SANDBOX_APP_SECRET")
    basic = base64.b64encode((app + ":" + secret).encode()).decode()
    result, _ = request(
        "https://sandbox.payhere.lk/merchant/v1/oauth/token",
        {"Authorization": "Basic " + basic, "Accept": "application/json"},
        "grant_type=client_credentials", form=True,
    )
    if not result.get("access_token") or str(result.get("scope", "")).upper() != "SANDBOX":
        raise ValueError("Sandbox token not confirmed")
    return result["access_token"]

def payhere():
    required("PAYHERE_SANDBOX_MERCHANT_ID")
    required("PAYHERE_SANDBOX_MERCHANT_SECRET")
    payhere_sandbox_token()
    return "Sandbox OAuth passed; checkout merchant secret presence only, payment not executed"

def fixture_amount(value):
    # Use decimal arithmetic rather than binary floating point.
    if isinstance(value, bool) or not isinstance(value, (int, float, str)):
        raise ValueError("Invalid amount")
    try:
        amount = Decimal(str(value))
    except InvalidOperation:
        raise ValueError("Invalid amount") from None
    if not amount.is_finite() or not 0 < amount <= Decimal("1000000"):
        raise ValueError("Invalid amount")
    if amount != amount.quantize(Decimal("0.01")):
        raise ValueError("Invalid amount precision")
    return amount

def validate_sandbox_receipt(result, order, expected, currency):
    if not isinstance(result, dict) or type(result.get("status")) is not int or result["status"] != 1:
        raise ValueError("Receipt lookup did not succeed")
    records = result.get("data")
    if not isinstance(records, list) or len(records) != 1 or not isinstance(records[0], dict):
        raise ValueError("Receipt is missing or ambiguous")
    receipt = records[0]
    payment_id = receipt.get("payment_id")
    if (type(payment_id) is not int or payment_id <= 0 or
            receipt.get("order_id") != order or receipt.get("status") != "RECEIVED" or
            receipt.get("currency") != currency or fixture_amount(receipt.get("amount")) != expected):
        raise ValueError("Receipt does not match the authorized fixture")

def payhere_readback():
    order = required("PAYHERE_SANDBOX_TEST_ORDER_ID")
    if not re.fullmatch(r"[A-Za-z0-9_-]{1,128}", order):
        raise ValueError("Invalid fixture order identifier")
    expected = fixture_amount(required("PAYHERE_SANDBOX_TEST_AMOUNT"))
    currency = required("PAYHERE_SANDBOX_TEST_CURRENCY")
    if currency not in ("LKR", "USD"):
        raise ValueError("Unsupported fixture currency")
    token = payhere_sandbox_token()
    result, _ = request(
        "https://sandbox.payhere.lk/merchant/v1/payment/search?" + urlencode({"order_id": order}),
        {"Authorization": "Bearer " + token, "Accept": "application/json"},
    )
    validate_sandbox_receipt(result, order, expected, currency)
    return "Unique received sandbox fixture matches expected order, amount and currency; no payment mutation"

def readback_main():
    try:
        message = "PASS: " + payhere_readback()
        code = 0
    except Missing as exc:
        message = "BLOCKED: missing " + str(exc)
        code = 1
    except HTTPError as exc:
        message = "FAIL: HTTP " + str(exc.code)
        code = 1
    except Exception:
        message = "FAIL: sandbox receipt lookup or fixture validation failed"
        code = 1
    print("PayHere read-only acceptance: " + message)
    return code

def main():
    failed = False
    rows = []
    for name, probe in (("Gemini", gemini), ("Stitch", stitch), ("PayHere sandbox", payhere)):
        try:
            message = "PASS: " + probe()
        except Missing as exc:
            message = "BLOCKED: missing " + str(exc)
            failed = True
        except HTTPError as exc:
            message = "FAIL: HTTP " + str(exc.code)
            failed = True
        except Exception:
            message = "FAIL: invalid provider response or connection error"
            failed = True
        print(name + ": " + message)
        rows.append("| " + name + " | " + message + " |")
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as out:
            out.write("## Credential probes (not release acceptance)\n\n| Provider | Result |\n|---|---|\n" + "\n".join(rows) + "\n")
    return int(failed)

if __name__ == "__main__":
    if sys.argv[1:] == ["--payhere-readback"]:
        sys.exit(readback_main())
    if sys.argv[1:]:
        sys.exit("Unsupported verification mode")
    sys.exit(main())
