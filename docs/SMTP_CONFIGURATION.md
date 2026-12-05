# SMTP configuration

SMTP sends verification, login OTP, recovery, invitation and security messages through the backend email service. Credentials must come from user secrets/environment/secret manager.

```text
Smtp__Host=<approved SMTP host>
Smtp__Port=587
Smtp__UseSsl=true
Smtp__UserName=<secret-backed username>
Smtp__Password=<secret>
Smtp__FromAddress=<verified sender>
Smtp__FromName=REQVIORA
Smtp__TimeoutSeconds=30
Smtp__MaxAttempts=3
Smtp__BaseRetryMilliseconds=250
```

Production validation requires TLS, host, valid port, username/password, sender, bounded timeout and 1–5 attempts. Prefer a STARTTLS submission port with certificate validation; do not disable TLS/certificate checks to make acceptance pass.

The email service validates recipient/sender envelopes, bounds subject/body, honors caller cancellation, retries only transient transport failures with bounded delay, and returns stable error codes. Login/verification workflows invalidate or retain tokens according to their tested delivery-failure semantics without exposing whether an account exists.

## Acceptance

Use only an approved isolated mailbox and the protected manual provider workflow. Confirm both server acceptance and actual inbox receipt; server acceptance alone is not delivery proof. Exercise verification, login OTP, resend/expiry/single-use and password recovery without printing recipient, code or credentials.

Local status on 2026-12-05: SMTP host/username/password/from/test-recipient configuration was absent. Offline transport/workflow tests passed; real TLS delivery was explicitly skipped. No email was sent.
