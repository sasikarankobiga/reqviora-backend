# OCR configuration

REQVIORA's preferred free OCR path is the private self-hosted Tesseract gateway in `services/ocr-gateway`.

## Capabilities and limits

- Tesseract language packs: English (`eng`) and Tamil (`tam`) together.
- Input: authenticated multipart `application/pdf`; scanned PDFs and image-based pages are rasterized by Poppler.
- Limits: 25,000,000 input bytes, 20 pages, 100,000 UTF-16 text units, 90-second processing deadline, per-process command bounds and `OMP_THREAD_LIMIT=1`.
- Security: TLS 1.2 minimum, bearer token of at least 32 bytes, bounded Content-Length, no transfer encoding, fixed provider/model fields, no filenames/bodies/headers/tokens in logs, non-root container user and no response caching.
- Errors: generic stable codes for size/media/page/encryption/model/auth/upload/processing failures.

## Run with the bundled container

Create a locally trusted TLS certificate/key and a random token outside the repository, then configure the OCR compose service. The API uses the same secret as `OCR__ApiKey` and the gateway URL as `OCR__Endpoint`:

```text
OCR__Enabled=true
OCR__Endpoint=https://ocr-gateway:8443/recognize
OCR__ApiKey=<same secret token>
OCR__Provider=HttpGateway
OCR__Model=document-ocr
OCR__TimeoutSeconds=120
OCR__MaxAttempts=3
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
