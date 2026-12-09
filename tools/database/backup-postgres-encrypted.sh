#!/usr/bin/env bash
# Operator-invoked logical backup of approved REQVIORA application schemas.
# No restore, database updates, scheduling, or network upload is performed.
set -euo pipefail
umask 077

: "${REQVIORA_BACKUP_APPROVED:?Set only after the source and backup scope are approved}"
: "${REQVIORA_BACKUP_SERVICE:?Approved libpq service name required}"
: "${REQVIORA_BACKUP_EXPECTED_DB:?Expected database name required}"
: "${REQVIORA_BACKUP_EXPECTED_ROLE:?Expected database role required}"
: "${REQVIORA_BACKUP_DIR:?Existing private encrypted backup destination required}"
: "${REQVIORA_BACKUP_RECIPIENTS:?Approved age public recipient file required}"

[[ "$REQVIORA_BACKUP_APPROVED" == yes ]] || { echo "Backup not approved." >&2; exit 1; }
[[ "$REQVIORA_BACKUP_SERVICE" =~ ^[A-Za-z0-9_-]+$ ]] || { echo "Invalid service name." >&2; exit 1; }
[[ -d "$REQVIORA_BACKUP_DIR" && -w "$REQVIORA_BACKUP_DIR" ]] || { echo "Private backup destination unavailable." >&2; exit 1; }
[[ -f "$REQVIORA_BACKUP_RECIPIENTS" && -r "$REQVIORA_BACKUP_RECIPIENTS" && -s "$REQVIORA_BACKUP_RECIPIENTS" ]] || { echo "Recipient file unavailable." >&2; exit 1; }
# Avoid inherited password variables and interactive prompts. Use an approved
# private libpq service/passfile and CA configuration outside the repository.
unset PGPASSWORD
for tool in pg_dump psql age sha256sum mktemp; do
  command -v "$tool" >/dev/null || { echo "Required tool unavailable: $tool" >&2; exit 1; }
done

connection="service=$REQVIORA_BACKUP_SERVICE sslmode=verify-full connect_timeout=15"
identity="$(psql -X -q -w --set=ON_ERROR_STOP=1 --dbname="$connection" --tuples-only --no-align --field-separator='|' --command="SELECT current_database(), current_user, COALESCE((SELECT ssl FROM pg_catalog.pg_stat_ssl WHERE pid = pg_backend_pid()), false);")"
expected="$REQVIORA_BACKUP_EXPECTED_DB|$REQVIORA_BACKUP_EXPECTED_ROLE|t"
[[ "$identity" == "$expected" ]] || { echo "Database identity or TLS mismatch; no backup taken." >&2; exit 1; }

# A dedicated new directory prevents overwriting an existing backup.
# The destination must be outside the checkout and on approved protected storage.
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
backup_dir="$(mktemp -d "$REQVIORA_BACKUP_DIR/reqviora-$stamp.XXXXXX")"
complete=false
cleanup() {
  if [[ "$complete" != true ]]; then
    rm -f -- "$backup_dir/reqviora.dump.age" "$backup_dir/SHA256SUMS"
    rmdir -- "$backup_dir" 2>/dev/null || true
  fi
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

# Stream directly into public-key encryption: no plaintext dump file.
# pg_dump uses a consistent database snapshot; it does not back up object
# storage, provider data, cluster roles, or other schemas.
pg_dump --no-password --dbname="$connection" --format=custom \
  --schema=public --schema=reqviora_review --strict-names --lock-wait-timeout=10s \
  | age --encrypt --recipients-file "$REQVIORA_BACKUP_RECIPIENTS" --output "$backup_dir/reqviora.dump.age"

[[ -s "$backup_dir/reqviora.dump.age" ]] || { echo "Encrypted backup is empty." >&2; exit 1; }
(
  cd "$backup_dir"
  sha256sum reqviora.dump.age > SHA256SUMS
)
complete=true
echo "Encrypted application-schema archive created. Restore and completeness not verified."
