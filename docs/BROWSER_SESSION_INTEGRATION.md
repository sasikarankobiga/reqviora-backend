# Browser session integration

Opt-in HTTPS browser authentication. Set BrowserSession:Enabled=true only with exact HTTPS frontend origins in Cors:AllowedOrigins. Host frontend and API on the same site (same registrable domain) for SameSite=Strict; cross-site cookies are intentionally unsupported. Local HTTPS must be configured for browser testing. Existing native/API bearer endpoints remain unchanged.

POST /api/auth/browser/login accepts the existing login request. POST /api/auth/browser/refresh and POST /api/auth/browser/logout use the host-only Secure HttpOnly refresh cookie. All three require the X-Reqviora-Browser: 1 header, an exact allowlisted HTTPS Origin and credentialed browser requests. The response contains access token and expiry, never refresh token. Frontend keeps access tokens in memory and invokes refresh on initial startup; do not store tokens in localStorage. Refresh rotates through the existing AuthService; logout revokes the token and expires the cookie. Existing admin MFA re-login restriction is retained.

Frontend integration must serialize refresh requests across tabs and handle 401 by returning to login. Provider and browser end-to-end tests are still required before enabling. No production settings or secrets were changed.
