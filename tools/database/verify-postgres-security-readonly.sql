\set ON_ERROR_STOP on

-- Metadata-only verification for an explicitly authorized PostgreSQL/Supabase target.
-- This script never selects application rows and cannot mutate the database.
BEGIN TRANSACTION READ ONLY;
SET LOCAL statement_timeout = '15s';
SET LOCAL lock_timeout = '3s';

SELECT current_database() AS database_name,
       current_user AS current_role,
       session_user AS session_role,
       current_setting('server_version') AS server_version,
       current_setting('transaction_read_only') AS transaction_read_only;

SELECT rolname,
       rolsuper,
       rolbypassrls,
       rolcanlogin
FROM pg_catalog.pg_roles
WHERE rolname IN (current_user, 'anon', 'authenticated', 'service_role')
ORDER BY rolname;

SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS migrations_table_exists \gset
\if :migrations_table_exists
SELECT "MigrationId", "ProductVersion"
FROM public."__EFMigrationsHistory"
ORDER BY "MigrationId";
\else
\echo '__EFMigrationsHistory is absent; no applied EF migration history can be verified.'
\endif

WITH protected_tables(table_name) AS (VALUES
    ('PaymentAuditRecords'),
    ('PaymentOrders'),
    ('PaymentRefunds'),
    ('PaymentTransactions'),
    ('ProjectEntitlements'),
    ('ProjectPricing'),
    ('AiUsageAttempts'),
    ('PrivacyRequests'),
    ('RateLimitBuckets'),
    ('StorageOrphanObservations'),
    ('StorageOrphanEvents')
)
SELECT expected.table_name,
       classes.oid IS NOT NULL AS table_exists,
       COALESCE(classes.relrowsecurity, false) AS rls_enabled,
       COALESCE(classes.relforcerowsecurity, false) AS rls_forced,
       owner_role.rolname AS table_owner
FROM protected_tables AS expected
LEFT JOIN pg_catalog.pg_class AS classes
       ON classes.relname = expected.table_name
      AND classes.relnamespace = 'public'::regnamespace
LEFT JOIN pg_catalog.pg_roles AS owner_role ON owner_role.oid = classes.relowner
ORDER BY expected.table_name;

WITH protected_tables(table_name) AS (VALUES
    ('PaymentAuditRecords'), ('PaymentOrders'), ('PaymentRefunds'), ('PaymentTransactions'),
    ('ProjectEntitlements'), ('ProjectPricing'), ('AiUsageAttempts'), ('PrivacyRequests'),
    ('RateLimitBuckets'), ('StorageOrphanObservations'), ('StorageOrphanEvents')
), access_roles(role_name) AS (
    VALUES ('anon'), ('authenticated'), ('service_role')
)
SELECT expected.table_name,
       access_roles.role_name,
       roles.oid IS NOT NULL AS role_exists,
       CASE WHEN roles.oid IS NULL OR classes.oid IS NULL THEN NULL
            ELSE has_table_privilege(roles.oid, classes.oid, 'SELECT') END AS can_select,
       CASE WHEN roles.oid IS NULL OR classes.oid IS NULL THEN NULL
            ELSE has_table_privilege(roles.oid, classes.oid, 'INSERT') END AS can_insert,
       CASE WHEN roles.oid IS NULL OR classes.oid IS NULL THEN NULL
            ELSE has_table_privilege(roles.oid, classes.oid, 'UPDATE') END AS can_update,
       CASE WHEN roles.oid IS NULL OR classes.oid IS NULL THEN NULL
            ELSE has_table_privilege(roles.oid, classes.oid, 'DELETE') END AS can_delete
FROM protected_tables AS expected
CROSS JOIN access_roles
LEFT JOIN pg_catalog.pg_roles AS roles ON roles.rolname = access_roles.role_name
LEFT JOIN pg_catalog.pg_class AS classes
       ON classes.relname = expected.table_name
      AND classes.relnamespace = 'public'::regnamespace
ORDER BY expected.table_name, access_roles.role_name;

WITH protected_tables(table_name) AS (VALUES
    ('PaymentAuditRecords'), ('PaymentOrders'), ('PaymentRefunds'), ('PaymentTransactions'),
    ('ProjectEntitlements'), ('ProjectPricing'), ('AiUsageAttempts'), ('PrivacyRequests'),
    ('RateLimitBuckets'), ('StorageOrphanObservations'), ('StorageOrphanEvents')
)
SELECT expected.table_name,
       policies.polname AS policy_name,
       policies.polpermissive AS permissive,
       policies.polcmd AS command,
       pg_get_expr(policies.polqual, policies.polrelid) AS using_expression,
       pg_get_expr(policies.polwithcheck, policies.polrelid) AS check_expression
FROM protected_tables AS expected
LEFT JOIN pg_catalog.pg_class AS classes
       ON classes.relname = expected.table_name
      AND classes.relnamespace = 'public'::regnamespace
LEFT JOIN pg_catalog.pg_policy AS policies ON policies.polrelid = classes.oid
ORDER BY expected.table_name, policies.polname;

WITH protected_tables(table_name) AS (VALUES
    ('PaymentAuditRecords'), ('PaymentOrders'), ('PaymentRefunds'), ('PaymentTransactions'),
    ('ProjectEntitlements'), ('ProjectPricing'), ('AiUsageAttempts'), ('PrivacyRequests'),
    ('RateLimitBuckets'), ('StorageOrphanObservations'), ('StorageOrphanEvents')
)
SELECT constraints.table_name,
       constraints.constraint_name,
       constraints.constraint_type
FROM information_schema.table_constraints AS constraints
JOIN protected_tables AS expected ON expected.table_name = constraints.table_name
WHERE constraints.table_schema = 'public'
ORDER BY constraints.table_name, constraints.constraint_type, constraints.constraint_name;

WITH protected_tables(table_name) AS (VALUES
    ('PaymentAuditRecords'), ('PaymentOrders'), ('PaymentRefunds'), ('PaymentTransactions'),
    ('ProjectEntitlements'), ('ProjectPricing'), ('AiUsageAttempts'), ('PrivacyRequests'),
    ('RateLimitBuckets'), ('StorageOrphanObservations'), ('StorageOrphanEvents')
)
SELECT indexes.tablename AS table_name,
       indexes.indexname AS index_name,
       indexes.indexdef AS index_definition
FROM pg_catalog.pg_indexes AS indexes
JOIN protected_tables AS expected ON expected.table_name = indexes.tablename
WHERE indexes.schemaname = 'public'
ORDER BY indexes.tablename, indexes.indexname;

ROLLBACK;
