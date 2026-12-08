#!/usr/bin/env bash
set -euo pipefail

: "${PGHOST:?PGHOST is required}"
: "${PGPORT:?PGPORT is required}"
: "${PGUSER:?PGUSER is required}"
: "${PGPASSWORD:?PGPASSWORD is required}"
: "${PGDATABASE:?PGDATABASE is required}"

# Only the disposable GitHub Actions service is supported.
[[ "${GITHUB_ACTIONS:-}" == true && "$PGHOST" == 127.0.0.1 && "$PGPORT" == 5432 && "$PGDATABASE" == postgres && -z "${PGHOSTADDR:-}" ]] || {
  echo "Restore drill requires the isolated Actions PostgreSQL fixture." >&2
  exit 1
}

expected_major="${POSTGRES_CLIENT_MAJOR:-16}"
declare -A postgres_tools
for tool in pg_dump pg_restore psql createdb dropdb; do
  tool_path="$(command -v "${tool}")"
  tool_version="$(${tool_path} --version)"
  if [[ ! "${tool_version}" =~ PostgreSQL\)\ ${expected_major}\. ]]; then
    echo "${tool} must be PostgreSQL ${expected_major}.x, found: ${tool_version}" >&2
    exit 1
  fi
  postgres_tools["${tool}"]="${tool_path}"
  echo "${tool}: ${tool_path} (${tool_version})"
done

server_version="$(${postgres_tools[psql]} --tuples-only --no-align --command="SHOW server_version;")"
if [[ "${server_version%%.*}" != "${expected_major}" ]]; then
  echo "PostgreSQL client/server major mismatch: client ${expected_major}, server ${server_version}." >&2
  exit 1
fi
echo "PostgreSQL server: ${server_version}"

source_fixture="$(${postgres_tools[psql]} --tuples-only --no-align \
  --command="SELECT to_regclass('reqviora_review.requirements') IS NOT NULL AND to_regclass('reqviora_review.events') IS NOT NULL AND to_regclass('reqviora_review.clarifications') IS NOT NULL;")"
if [[ "${source_fixture}" != "t" ]]; then
  echo "Expected review schema CI fixture tables are missing." >&2
  exit 1
fi
source_tables="$(${postgres_tools[psql]} --tuples-only --no-align \
  --command="SELECT count(*) FROM pg_catalog.pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema');")"

 Varmitha
# Compare row counts and deterministic SHA-256 content fingerprints without
# printing review data. Empty review tables still do not prove populated recovery.
review_fingerprint() {
  "${postgres_tools[psql]}" -X -q --set=ON_ERROR_STOP=1 --dbname="$1" \
    --tuples-only --no-align --command="
      SET TIME ZONE 'UTC';
      SELECT 'requirements', count(*),
        encode(sha256(convert_to(coalesce(string_agg(to_jsonb(r)::text, E'\\n' ORDER BY r.project_id, r.requirement_id), ''), 'UTF8')), 'hex')
        FROM reqviora_review.requirements r
      UNION ALL
      SELECT 'events', count(*),
        encode(sha256(convert_to(coalesce(string_agg(to_jsonb(r)::text, E'\\n' ORDER BY r.event_id), ''), 'UTF8')), 'hex')
        FROM reqviora_review.events r
      UNION ALL
      SELECT 'clarifications', count(*),
        encode(sha256(convert_to(coalesce(string_agg(to_jsonb(r)::text, E'\\n' ORDER BY r.project_id, r.requirement_id, r.question_id), ''), 'UTF8')), 'hex')
        FROM reqviora_review.clarifications r
      ORDER BY 1;"
}
source_fingerprint="$(review_fingerprint "$PGDATABASE")"

fixture_counts_sql="SELECT (SELECT count(*) FROM reqviora_review.requirements), (SELECT count(*) FROM reqviora_review.events), (SELECT count(*) FROM reqviora_review.clarifications);"
source_counts="$("${postgres_tools[psql]}" -X --tuples-only --no-align --command="$fixture_counts_sql")"
 develop

restore_database="reqviora_restore_drill_$(openssl rand -hex 12)"
restore_created=false
work_directory="$(mktemp -d "${RUNNER_TEMP:-/tmp}/reqviora-backup.XXXXXX")"
dump_file="${work_directory}/reqviora.dump"

cleanup() {
  if [[ "$restore_created" == true ]]; then
    "${postgres_tools[dropdb]}" --if-exists --force "${restore_database}" >/dev/null 2>&1 || true
  fi
  rm -f -- "${dump_file}" "${dump_file}.sha256"
  rmdir -- "${work_directory}" 2>/dev/null || true
}
trap cleanup EXIT

"${postgres_tools[pg_dump]}" --format=custom --no-owner --no-privileges --file="${dump_file}" "${PGDATABASE}"
sha256sum "${dump_file}" > "${dump_file}.sha256"
sha256sum --check "${dump_file}.sha256"

"${postgres_tools[createdb]}" "${restore_database}"
restore_created=true
"${postgres_tools[pg_restore]}" --exit-on-error --no-owner --no-privileges \
  --dbname="${restore_database}" "${dump_file}"

restored_tables="$(${postgres_tools[psql]} --dbname="${restore_database}" --tuples-only --no-align \
  --command="SELECT count(*) FROM pg_catalog.pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema');")"
restored_fixture="$(${postgres_tools[psql]} --dbname="${restore_database}" --tuples-only --no-align \
  --command="SELECT to_regclass('reqviora_review.requirements') IS NOT NULL AND to_regclass('reqviora_review.events') IS NOT NULL AND to_regclass('reqviora_review.clarifications') IS NOT NULL;")"
 Varmitha
restored_fingerprint="$(review_fingerprint "$restore_database")"
if [[ "${restored_tables}" != "${source_tables}" || "${restored_fixture}" != "t" || "$restored_fingerprint" != "$source_fingerprint" ]]; then
  echo "Restore drill schema or review content verification failed (source=${source_tables}, restored=${restored_tables})." >&2

 develop
  exit 1
fi

echo "Backup checksum verified and ${restored_tables} table(s) restored into isolated database ${restore_database}."
