"""Disposable loopback SMTP receiver: mandatory STARTTLS, no relay.

Accept only the reserved fixture recipient. Never print message bodies.
"""
import email
import email.policy
import pathlib
import socket
import ssl
import sys

root = pathlib.Path(sys.argv[1])
context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
context.load_cert_chain(root / "smtp.crt", root / "smtp.key")
with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
    listener.bind(("127.0.0.1", 0))
    listener.listen(4)
    listener.settimeout(90)
    (root / "port").write_text(str(listener.getsockname()[1]), encoding="ascii")
    count = 0
    while count < 2:
        conn, _ = listener.accept()
        conn.settimeout(20)
        reader = conn.makefile("rb")
        tls = False
        recipient = False
        sender = False
        try:
            conn.sendall(b"220 localhost isolated fixture\r\n")
            while True:
                raw = reader.readline(8193)
                if not raw or len(raw) > 8192:
                    break
                line = raw.strip().upper()
                if line.startswith(b"EHLO "):
                    conn.sendall(b"250-localhost\r\n250 STARTTLS\r\n" if not tls else b"250 localhost\r\n")
                elif line == b"STARTTLS" and not tls:
                    conn.sendall(b"220 Ready for TLS\r\n")
                    reader.close()
                    conn = context.wrap_socket(conn, server_side=True)
                    reader = conn.makefile("rb")
                    tls = True
                elif line.startswith(b"MAIL FROM:") and tls:
                    sender = True
                    recipient = False
                    conn.sendall(b"250 Sender accepted\r\n")
                elif line.startswith(b"RCPT TO:<SMTP-FIXTURE@EXAMPLE.TEST>") and tls and sender:
                    recipient = True
                    conn.sendall(b"250 Recipient accepted\r\n")
                elif line == b"DATA" and tls and recipient:
                    conn.sendall(b"354 End with dot\r\n")
                    body = bytearray()
                    while True:
                        part = reader.readline(8193)
                        if not part or len(body) + len(part) > 100000:
                            raise ValueError("Invalid fixture message.")
                        if part == b".\r\n":
                            break
                        body.extend(part[1:] if part.startswith(b"..") else part)
                    parsed = email.message_from_bytes(bytes(body), policy=email.policy.default)
                    plain = parsed.get_body(preferencelist=("plain",))
                    if plain is None:
                        raise ValueError("Missing fixture text.")
                    count += 1
                    (root / f"message-{count}.txt").write_text(plain.get_content(), encoding="utf-8")
                    conn.sendall(b"250 Fixture accepted\r\n")
                    sender = recipient = False
                elif line == b"RSET":
                    sender = recipient = False
                    conn.sendall(b"250 Reset\r\n")
                elif line == b"QUIT":
                    conn.sendall(b"221 Goodbye\r\n")
                    break
                else:
                    conn.sendall(b"550 Rejected by isolated fixture\r\n")
        finally:
            reader.close()
            conn.close()
