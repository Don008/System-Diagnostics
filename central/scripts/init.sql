\set ON_ERROR_STOP on
SELECT trim(pg_read_file('/run/secrets/password')) AS secret \gset
CREATE ROLE diagnostics LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD :'secret';
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT CONNECT ON DATABASE central TO diagnostics;
GRANT USAGE, CREATE ON SCHEMA public TO diagnostics;
