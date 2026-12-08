#!/bin/bash
# Выполняется один раз при создании тома БД: создаёт учётную запись приложения без прав суперпользователя.
set -e
psql -v ON_ERROR_STOP=1 -v app_user="$APP_DB_USER" -v app_pass="$APP_DB_PASSWORD" --username "$POSTGRES_USER" --dbname postgres <<'SQL'
SELECT format('CREATE ROLE %I LOGIN PASSWORD %L NOSUPERUSER NOCREATEDB NOCREATEROLE', :'app_user', :'app_pass') \gexec
SELECT format('ALTER DATABASE event_management OWNER TO %I', :'app_user') \gexec
SQL
