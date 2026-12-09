# REQVIORA backup and recovery guide

Status as of 09 December 2026: the encrypted operator backup passed a synthetic PostgreSQL drill. Live backup, hosting and scheduling remain pending.

## Backup scope

The existing .github/scripts/postgres-backup-restore-drill.sh is restricted to the disposable GitHub Actions fixture. Its temporary-database creation and cleanup must not be repurposed for the shared Supabase project.

The new tools/database/backup-postgres-encrypted.sh is a separate opt-in operator tool. It streams a custom-format logical dump of the public and reqviora_review schemas through age public-key encryption, with no plaintext dump file. It requires an approved libpq service, verified TLS, matching database name/role, a private destination and an explicit recipient file. The SHA-256 checksum detects accidental archive corruption; it is not proof of successful recovery or authenticity by itself.

Confirm that the approved source contains only the intended REQVIORA data within these schemas. The database name and role check alone cannot uniquely identify a Supabase project. Independently confirm the project reference, exact service host, role, CA and scope before authorizing the script. It deliberately does not dump all Supabase-managed schemas or cluster globals. Missing schemas or backup failures stop the operation.

## Required prerequisites (not provisioned here)

- Authorized trusted operator workstation, compatible PostgreSQL client tools, age and Bash.
- Approved direct PostgreSQL connection (or an explicitly approved session-mode pooler), verified TLS and protected libpq service/passfile outside the repository. Never embed a password in commands, Git, or logs.
- Private backup destination outside the checkout, approved encryption recipient file and independently protected recovery identities. Do not lose the private recovery key or store it alongside the only backup.
- Owner-approved backup scope, frequency, retention, legal holds and recovery point/time objectives. No retention duration or automatic deletion is assumed.
- Confirm tool versions and capacity, and ensure the approved role can read the intended schema objects. Do not broaden privileges simply to bypass an error.

## Operator invocation after approval

Set these environment variables without secret values in the repository:
- REQVIORA_BACKUP_SERVICE: approved libpq service name.
- REQVIORA_BACKUP_EXPECTED_DB and REQVIORA_BACKUP_EXPECTED_ROLE: exact expected identity.
- REQVIORA_BACKUP_DIR: existing private backup destination.
- REQVIORA_BACKUP_RECIPIENTS: path to approved age public recipients.
- REQVIORA_BACKUP_APPROVED=yes: only after explicit approval of source and scope.

Then run from the repository root:

```sh
bash tools/database/backup-postgres-encrypted.sh
```

The output is a unique directory containing reqviora.dump.age and SHA256SUMS. Preserve an independently controlled copy of the checksum and backup metadata, including source identity, timestamp, repository revision, operator and archive location. Confirm recovery separately by restoring the validated archive into an isolated database.

## Additional recovery inventory

| Asset | Required protection |
| --- | --- |
| Application PostgreSQL schemas | Encrypted logical archive; reviewed migration history and access-control metadata |
| Supabase private bucket or local private-artifacts volume | Independently encrypted object backup, object-to-database inventory and consistent recovery point |
| Data Protection keys and encryption certificate | Separately secured recoverable copy; preserve access to the required decryption material |
| Deployment secrets and configuration | Approved secret manager and recoverable versioned non-secret configuration |
| Provider-managed schemas, roles, extensions and external services | Review scope and document separate recovery procedures where needed |

Coordinate database and object snapshots or pause authorized writes when necessary to achieve a consistent recovery point. The database script does not back up the files stored in a bucket or a local volume.

## Recovery procedure (authorized isolated target)

1. Confirm the encrypted archive, trusted checksum, decryption identity and compatible restore tooling.
2. Provision an isolated disposable restore target, not the active Supabase database. Review extension dependencies, roles, grants, ownership, RLS and cross-schema dependencies before restoration.
3. Inspect the archive table of contents with `pg_restore --list` before the restore. A new PostgreSQL database normally already contains the `public` schema. If the archive lists `SCHEMA - public`, comment out just that creation entry in a copy of the list after confirming the isolated target's schema is empty and has the expected ownership. Restore with `pg_restore --use-list=<reviewed-list> --exit-on-error`. Retain the table, constraint, index, data, policy and grant entries. Check the target's schema ownership and privileges separately. The active database stays outside the restore procedure.
4. Reconcile application schema and migration history, constraints, sequence values, representative data integrity, security policies and object inventory. Record actual recovery duration and limitations.
5. Obtain separate approval for any production recovery or cutover. Keep destructive account deletion blocked. Apply approved legal-hold, retention and deletion-propagation decisions to backups.

## Synthetic encrypted recovery evidence

PostgreSQL 16.16 and `age` 1.4.0 ran from checksum-verified portable distributions. The operator script used a TLS-verified loopback connection to dump fixture data from `public` and `reqviora_review` directly to an encrypted archive. The archive checksum matched. The first restore reproduced the pre-existing `public` schema conflict. The repeat used a reviewed list excluding just that schema creation entry. Decryption streamed into a separate disposable restore database and verified a cross-schema record join, foreign key, index, row-level security policy and omission of an out-of-scope schema. The cluster was stopped and the archive and synthetic recovery keys were removed.

Live application data and private object recovery still require an approved source, destination, independently protected identity, retention policy and recovery exercise.
