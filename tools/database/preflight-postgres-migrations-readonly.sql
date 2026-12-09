\set ON_ERROR_STOP on
-- Read-only PostgreSQL migration preflight; repository baseline dcacb2e6a97d1d6c7d318ea61adb8704a34c06e8.
-- Run only against an explicitly authorized database. No application rows are read.
-- Refresh the expected inventory when migrations are added. Never apply DDL from this report.
BEGIN TRANSACTION READ ONLY;
SET LOCAL statement_timeout = '15s';
SET LOCAL lock_timeout = '3s';

SELECT current_database() AS database_name, current_user AS current_role,
       session_user AS session_role, current_setting('server_version') AS server_version,
       current_setting('transaction_read_only') AS transaction_read_only;

SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS history_exists \gset
\if :history_exists
WITH expected(ordinal, migration_id) AS (VALUES
    (1, '20261118031540_InitialCreate'),
    (2, '20261118085932_AddAuthenticationSessions'),
    (3, '20261119052911_ProjectDraftApprovalAndExports'),
    (4, '20261120033926_ProductionIntegrations'),
    (5, '20261120063148_AccountSecurityAndSupabaseHardening'),
    (6, '20261125062108_SetEmailVerifiedDefaultFalse'),
    (7, '20261125063334_AddUserSessionVersion'),
    (8, '20261125085005_AddPersistentAiJobs'),
    (9, '20261125090542_PersistDocumentIntelligence'),
    (10, '20261125095515_PersistVoiceTranscripts'),
    (11, '20261125113756_AddUserAdministrationState'),
    (12, '20261125120753_CompleteMcpGrantLifecycle'),
    (13, '20261125122202_AddExportJobDiagnostics'),
    (14, '20261126051526_AddValidationHealth'),
    (15, '20261126052414_AddPlatformSettingVersions'),
    (16, '20261126053530_AddSupportIncidentManagement'),
    (17, '20261126061555_AddProjectInvitationLifecycle'),
    (18, '20261126112815_AddSecureBillingLifecycle'),
    (19, '20261126115542_AddProjectPaymentOrders'),
    (20, '20261126122434_AddPaymentRefundRequests'),
    (21, '20261129100257_AddBusinessReferences'),
    (22, '20261202100000_AddUserProfileImage'),
    (23, '20261203042948_HardenMandatoryLoginOtp'),
    (24, '20261203103909_RecordAiJobProviderUsage'),
    (25, '20261203110257_AddPrivacyUsageAndRateWindows'),
    (26, '20261203112318_RecordStorageQuarantineObservations'),
    (27, '20261203114544_AddStorageOrphanTransitionHistory'),
    (28, '20261204130000_HardenRemainingPrivateTables'),
    (29, '20261205052219_AddAccountDeletionExecutionLifecycle'),
    (30, '20261208132208_AddAccountDeletionPreparation'),
    (31, '20261208160000_HardenBusinessReferenceFunctionSearchPath')
), applied AS (
    SELECT "MigrationId" AS migration_id, "ProductVersion" AS product_version
    FROM public."__EFMigrationsHistory"
), comparison AS (
    SELECT e.ordinal, COALESCE(e.migration_id, a.migration_id) AS migration_id,
           a.product_version,
           CASE WHEN e.migration_id IS NULL THEN 'UNKNOWN_APPLIED'
                WHEN a.migration_id IS NULL THEN 'NOT_RECORDED'
                ELSE 'RECORDED_APPLIED' END AS status
    FROM expected e FULL OUTER JOIN applied a USING (migration_id)
), assessed AS (
    SELECT *, min(ordinal) FILTER (WHERE status = 'NOT_RECORDED') OVER () AS first_missing
    FROM comparison
)
SELECT ordinal, migration_id, product_version, status,
       CASE WHEN status = 'UNKNOWN_APPLIED' THEN 'STOP: unexpected history'
            WHEN status = 'RECORDED_APPLIED' AND ordinal > first_missing THEN 'STOP: history gap'
            WHEN status = 'NOT_RECORDED' THEN 'Review before applying'
            ELSE 'Recorded only; verify schema' END AS review
FROM assessed
ORDER BY ordinal NULLS LAST, migration_id;
\else
\echo 'STOP: public.__EFMigrationsHistory absent; do not assume the database is empty or initialize it blindly.'
\endif

-- Recent privacy tables: inspect existence, RLS and ownership without reading data.
WITH expected(table_name) AS (
    VALUES ('AccountDeletionCheckpoints'), ('AccountDeletionOwnershipTransfers')
)
SELECT e.table_name, c.oid IS NOT NULL AS table_exists,
       c.relrowsecurity AS rls_enabled, c.relforcerowsecurity AS rls_forced,
       r.rolname AS table_owner
FROM expected e
LEFT JOIN pg_catalog.pg_class c ON c.relname = e.table_name
    AND c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p')
LEFT JOIN pg_catalog.pg_roles r ON r.oid = c.relowner
ORDER BY e.table_name;

-- Check effective privileges (including inherited grants) for existing API roles.
WITH expected(table_name) AS (
    VALUES ('AccountDeletionCheckpoints'), ('AccountDeletionOwnershipTransfers')
), api_roles(role_name) AS (
    VALUES ('anon'), ('authenticated'), ('service_role')
)
SELECT e.table_name, a.role_name, r.oid IS NOT NULL AS role_exists,
       CASE WHEN c.oid IS NOT NULL AND r.oid IS NOT NULL
            THEN has_table_privilege(r.oid, c.oid, 'SELECT') END AS can_select,
       CASE WHEN c.oid IS NOT NULL AND r.oid IS NOT NULL
            THEN has_table_privilege(r.oid, c.oid, 'INSERT') END AS can_insert,
       CASE WHEN c.oid IS NOT NULL AND r.oid IS NOT NULL
            THEN has_table_privilege(r.oid, c.oid, 'UPDATE') END AS can_update,
       CASE WHEN c.oid IS NOT NULL AND r.oid IS NOT NULL
            THEN has_table_privilege(r.oid, c.oid, 'DELETE') END AS can_delete
FROM expected e CROSS JOIN api_roles a
LEFT JOIN pg_catalog.pg_class c ON c.relname = e.table_name
    AND c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p')
LEFT JOIN pg_catalog.pg_roles r ON r.rolname = a.role_name
ORDER BY e.table_name, a.role_name;

-- Inspect the business-reference trigger function's stored search_path.
SELECT p.oid::regprocedure AS function_identity, p.proconfig AS function_settings
FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
WHERE n.nspname = 'public' AND p.proname = 'reqviora_preserve_business_reference'
    AND p.pronargs = 0;

ROLLBACK;
