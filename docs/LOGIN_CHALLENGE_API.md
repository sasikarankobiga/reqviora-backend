# Dedicated login challenge contract

- POST /api/auth/login/challenge: email, password, optional deviceId. 202 email_otp_required includes challengeId, expiresAt, resendAvailableAt, attemptsRemaining. No session credentials issued. Retrying the start endpoint uses the existing resend cooldown and throttling. 401 for rejected credentials; 503 when no active challenge is available.
- POST /api/auth/login/challenge/verify: same credentials and deviceId, otpCode, challengeId. 200 returns legacy bearer token pair; invalid/stale/mismatched challenges return 401.
- POST /api/auth/browser/login/challenge/verify: same verification body, returns browser access and CSRF token, with refresh credential in existing HttpOnly cookie.
- Admins get admin_mfa_required and must use existing administrator TOTP/recovery login; never email OTP.
- Password, current context, challenge ID, expiry, attempt limit and atomic single-use consumption remain enforced by the existing security service. Legacy login endpoints remain compatible.
- Keep credentials only in transient memory during the challenge. Do not log them. Use HTTPS.
