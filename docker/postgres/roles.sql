-- Database identities. Idempotent; contains no passwords.
--   bootstrap superuser  local socket only, no password (administration, pg_dumpall)
--   expense_owner        owns the schema, runs migrations
--   expense_app          the API: data only
--   expense_backup       pg_dump: read only, local socket only
-- Run as the bootstrap superuser, in the application database:
--   scripts/setup-database-roles.py, and scripts/deploy-finance-integration.py after a migration.
\set ON_ERROR_STOP on
BEGIN;
SET LOCAL lock_timeout = '5s';
SELECT pg_advisory_xact_lock(hashtext('expense-database-roles')) \g /dev/null

SELECT format('CREATE ROLE %I LOGIN', name)
  FROM unnest(ARRAY['expense_owner', 'expense_app', 'expense_backup']) AS name
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = name) \gexec
ALTER ROLE expense_owner  NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
ALTER ROLE expense_app    NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
ALTER ROLE expense_backup NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD NULL;
GRANT pg_read_all_data TO expense_backup;

-- This server holds one application. Nothing else may be reached from its roles.
REVOKE ALL ON DATABASE postgres, template1 FROM PUBLIC;
SELECT format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database()) \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO expense_owner, expense_app, expense_backup', current_database()) \gexec
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO expense_owner;
GRANT USAGE ON SCHEMA public TO expense_app, expense_backup;

SELECT format('ALTER TABLE public.%I OWNER TO expense_owner', relname)
  FROM pg_class
 WHERE relnamespace = 'public'::regnamespace AND relkind IN ('r', 'p')
   AND relowner <> 'expense_owner'::regrole \gexec

GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO expense_app;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO expense_app;
ALTER DEFAULT PRIVILEGES FOR ROLE expense_owner IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO expense_app;
ALTER DEFAULT PRIVILEGES FOR ROLE expense_owner IN SCHEMA public
    GRANT USAGE ON SEQUENCES TO expense_app;

-- The API never uses the migration history, and never changes a deletion receipt.
SELECT 'REVOKE ALL ON public."__EFMigrationsHistory" FROM expense_app'
 WHERE to_regclass('public."__EFMigrationsHistory"') IS NOT NULL \gexec
SELECT 'REVOKE UPDATE, DELETE ON public."AccountDeletionRecords" FROM expense_app'
 WHERE to_regclass('public."AccountDeletionRecords"') IS NOT NULL \gexec
COMMIT;
