-- Reapply after all requirement-review objects are deployed. This is safe to rerun.
-- Run as the private backend database role that owns the review objects.
REVOKE ALL ON SCHEMA reqviora_review FROM PUBLIC;
REVOKE ALL ON ALL TABLES IN SCHEMA reqviora_review FROM PUBLIC;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA reqviora_review FROM PUBLIC;
REVOKE ALL ON ALL ROUTINES IN SCHEMA reqviora_review FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA reqviora_review REVOKE ALL ON TABLES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA reqviora_review REVOKE ALL ON SEQUENCES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA reqviora_review REVOKE ALL ON ROUTINES FROM PUBLIC;

DO $$
DECLARE
    client_role text;
BEGIN
    FOREACH client_role IN ARRAY ARRAY['anon', 'authenticated', 'service_role']
    LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = client_role) THEN
            EXECUTE format('REVOKE ALL ON SCHEMA reqviora_review FROM %I', client_role);
            EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA reqviora_review FROM %I', client_role);
            EXECUTE format('REVOKE ALL ON ALL SEQUENCES IN SCHEMA reqviora_review FROM %I', client_role);
            EXECUTE format('REVOKE ALL ON ALL ROUTINES IN SCHEMA reqviora_review FROM %I', client_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA reqviora_review REVOKE ALL ON TABLES FROM %I', client_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA reqviora_review REVOKE ALL ON SEQUENCES FROM %I', client_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA reqviora_review REVOKE ALL ON ROUTINES FROM %I', client_role);
        END IF;
    END LOOP;
END $$;
