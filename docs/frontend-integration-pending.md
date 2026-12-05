# Frontend integration pending

Evidence date: 2026-12-05 (Asia/Colombo)

No frontend repository was modified. The latest observed frontend `develop` head is
`960e0e70a9f12cf3eef649d01d1e2f1d54d1bc1f`; the synchronized backend
`Kobiga`/`develop` head is `ee3d82c403f21cfe1a9f85cbe93c0109db7790c1`.

Frontend Actions run 47499570263 passed its HTTP and three Chrome acceptance
variants for frontend `960e0e70`, but `.github/workflows/isolated-backend-smoke.yml`
pins backend `c3bb55c00005a916d6fa35a77d59db226e051931`. Therefore the exact tested pair
is frontend `960e0e70` plus backend `c3bb55c`; it is not evidence for the latest
backend head.

Frontend-team action: update only the workflow's backend checkout `ref` from
`c3bb55c00005a916d6fa35a77d59db226e051931` to
`ee3d82c403f21cfe1a9f85cbe93c0109db7790c1` (or an owner-approved immutable
release tag resolving to that commit), rerun all four matrix variants, and record
the resulting run URL. Do not replace this pin with a moving branch if the run is
intended to provide reproducible release evidence.

The backend exposes the authoritative billing routes documented in
`final-api-contract-matrix.md`. Legacy `/workflow-intelligence/*` calls should be
reconciled by the frontend rather than adding unapproved duplicate backend
compatibility endpoints.

