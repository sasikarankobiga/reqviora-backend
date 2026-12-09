# OCR configuration

REQVIORA's preferred free OCR path is the private self-hosted Tesseract gateway in `services/ocr-gateway`.

## Capabilities and limits

- Tesseract language packs: English (`eng`) and Tamil (`tam`) together.
- Input: authenticated multipart `application/pdf`; scanned PDFs and image-based pages are rasterized by Poppler.
- Limits: 25,000,000 input bytes, 20 pages, 100,000 UTF-16 text units, 90-second processing deadline, per-process command bounds and `OMP_THREAD_LIMIT=1`.
- Security: TLS 1.2 minimum, bearer token of at least 32 bytes, bounded Content-Length, no transfer encoding, fixed provider/model fields, no filenames/bodies/headers/tokens in logs, non-root container user and no response caching.
- Errors: generic stable codes for size/media/page/encryption/model/auth/upload/processing failures.

## Run with the bundled container

Choose one topology; the standalone gateway and root API compose projects do not automatically share a Docker network.

### Containerized API (opt-in integration)

The root `docker-compose.ocr.yml` overlay adds the gateway to a private internal network shared with the API, without publishing the OCR port to the host. The API retains its existing default network for database and external provider access.

Prepare these values in the deployment environment or a protected environment file outside the repository:

- `OCR_GATEWAY_TOKEN`: cryptographically random token of at least 32 UTF-8 bytes, shared by API and gateway.
- `OCR_TLS_CERT_FILE` and `OCR_TLS_KEY_FILE`: absolute paths to the server certificate chain and private key. The certificate must have DNS SAN `ocr-gateway`. Make the mounted files readable by the gateway container UID 10001; restrict the private key to authorized readers, never make it world-readable.
- `OCR_CA_BUNDLE_FILE`: absolute path to a PEM trust bundle readable by the non-root API container. Include the normal system/public trust roots as well as the issuing private CA, if used, so other HTTPS providers remain trusted. This is a public certificate bundle, not a private key.
- All existing required root compose settings, including database, authentication, SMTP and data protection configuration, must be provisioned separately.

From the repository root, on an approved Docker-capable deployment machine, the opt-in command is:

```sh
docker compose -f docker-compose.yml -f docker-compose.ocr.yml up -d --build
```

This command starts the root stack (including its PostgreSQL and ClamAV services); do not use it against an existing hosted environment without reviewing the database and deployment configuration. The overlay explicitly enables OCR and shares the gateway token with the API. It does not disable TLS validation or alter the base compose defaults. Service start ordering is not a readiness or live extraction guarantee.

### Host-based API with standalone OCR container

Use `docker compose -f services/ocr-gateway/compose.yml up -d --build` from the repository root. Set the gateway token and TLS certificate/key paths as required by that compose file. Its loopback port is `8443`; set the host API endpoint to `https://localhost:8443/recognize` (certificate DNS SAN `localhost`, issuing CA trusted by the host API). If using a different hostname, its DNS resolution and certificate SAN must agree. The `ocr-gateway` hostname below is for the integrated overlay, not the standalone host configuration.

The API uses the same secret as `OCR__ApiKey` and the gateway URL as `OCR__Endpoint`. Example for the containerized topology:

```text
OCR__Enabled=true
OCR__Endpoint=https://ocr-gateway:8443/recognize
OCR__ApiKey=<same secret token>
OCR__Provider=HttpGateway
OCR__Model=document-ocr
OCR__TimeoutSeconds=120
OCR__MaxAttempts=1
OCR__BaseRetryMilliseconds=250
```

The production HTTP adapter disables redirects/cookies/logging, validates exact content length, bounds the complete JSON response to 2,000,000 decoded characters, rejects duplicate properties/excessive nesting and preserves page evidence. Ambiguous timeouts are not automatically replayed.

## Acceptance

The gateway smoke must prove unauthorized rejection, invalid-file rejection and actual raster PDF extraction. Add a Tamil synthetic fixture/check before treating Tamil as live accepted; the installed `tesseract-ocr-tam` package is necessary but is not evidence of extraction quality.

Local status on 2026-12-05:

- Python syntax checks for gateway/smoke scripts: passed.
- Poppler `pdfinfo`/`pdftoppm`: available.
- Docker, WSL, Tesseract and Tamil language data: unavailable on this workstation.
- OCR live acceptance: skipped by the test suite because no approved endpoint/key was configured.
- Adapter/parser automated tests: passed as part of the 108 focused tests and full suite.

Therefore actual English/Tamil Tesseract extraction is an external local-tooling blocker for this run, not a pass.
