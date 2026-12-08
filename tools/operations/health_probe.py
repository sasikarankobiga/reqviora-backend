#!/usr/bin/env python3
"""Read-only REQVIORA liveness and readiness probe for external monitoring."""
import argparse
import json
import ssl
import sys
import time
import urllib.error
import urllib.parse
import urllib.request


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def origin(value, allow_loopback_http=False):
    parts = urllib.parse.urlsplit(value)
    if (not parts.hostname or parts.username is not None or parts.password is not None
            or parts.path not in ("", "/") or parts.query or parts.fragment):
        raise ValueError("Expected an origin without credentials or extra URL components.")
    _ = parts.port
    if parts.scheme != "https" and not (allow_loopback_http and parts.scheme == "http"
                                        and parts.hostname in ("127.0.0.1", "::1")):
        raise ValueError("HTTPS required except explicit local fixture mode.")
    return urllib.parse.urlunsplit((parts.scheme, parts.netloc, "", "", ""))


def check(base, timeout, ca_file=None, allow_loopback_http=False):
    base = origin(base, allow_loopback_http)
    tls = ssl.create_default_context(cafile=ca_file)
    client = urllib.request.build_opener(
        urllib.request.ProxyHandler({}), NoRedirect(), urllib.request.HTTPSHandler(context=tls))
    result = {}
    for name in ("live", "ready"):
        start = time.monotonic()
        status = None
        healthy = False
        try:
            request = urllib.request.Request(base + "/health/" + name,
                                             headers={"Accept": "text/plain", "User-Agent": "ReqvioraHealthProbe/1"})
            with client.open(request, timeout=timeout) as response:
                status = response.status
                body = response.read(65)
                healthy = status == 200 and len(body) < 65 and body.strip() == b"Healthy"
        except urllib.error.HTTPError as error:
            status = error.code
            error.close()
        except (OSError, ValueError):
            pass
        result[name] = {"healthy": healthy, "http_status": status,
                        "latency_ms": round((time.monotonic() - start) * 1000, 2)}
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("origin")
    parser.add_argument("--timeout", type=int, default=8)
    parser.add_argument("--ca-file", help="Optional explicitly trusted CA certificate")
    parser.add_argument("--allow-loopback-http", action="store_true", help="Disposable local fixture only")
    args = parser.parse_args()
    if not 1 <= args.timeout <= 30:
        parser.error("Timeout must be between 1 and 30 seconds.")
    try:
        result = check(args.origin, args.timeout, args.ca_file, args.allow_loopback_http)
    except (ValueError, OSError):
        print("Invalid monitoring origin or trust configuration.", file=sys.stderr)
        return 2
    print(json.dumps(result, sort_keys=True))
    return 0 if all(entry["healthy"] for entry in result.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
