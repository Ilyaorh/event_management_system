-- Обновление базы, созданной старой версией (EnsureCreated, до внедрения миграций), без потери данных.
--
-- 1) Резервная копия (Windows PowerShell, Docker):
--      docker exec event_management_db pg_dump -U postgres -Fc -f /tmp/backup.dump event_management
--      docker cp event_management_db:/tmp/backup.dump .\backup.dump
-- 2) Запуск (app_pass = значение APP_DB_PASSWORD из .env):
--      docker cp db\upgrade_from_ensurecreated.sql event_management_db:/tmp/upgrade.sql
--      docker exec event_management_db psql -U postgres -d event_management -v app_user=event_app -v app_pass=<APP_DB_PASSWORD> -f /tmp/upgrade.sql
--    Без Docker:
--      psql -U postgres -d event_management -v app_user=event_app -v app_pass=<APP_DB_PASSWORD> -f db/upgrade_from_ensurecreated.sql
--
-- Все изменения выполняются в одной транзакции: при любой ошибке база остаётся в исходном состоянии.
-- Скрипт можно запускать повторно. После него приложение видит базу как созданную миграцией InitialCreate.
\set ON_ERROR_STOP on

BEGIN;

-- Предварительная проверка данных на соответствие новым ограничениям длины и CHECK-ограничениям
DO $$
DECLARE problems text := '';
BEGIN
  IF EXISTS (SELECT 1 FROM "Accounts" WHERE length("Login") > 64 OR length("DisplayName") > 200 OR length("PasswordHash") > 256) THEN
    problems := problems || E'\n- Accounts: Login > 64, DisplayName > 200 или PasswordHash > 256 символов';
  END IF;
  IF EXISTS (SELECT 1 FROM "Accounts" WHERE "Role" NOT IN ('Admin', 'Organizer')) THEN
    problems := problems || E'\n- Accounts: недопустимая роль (допустимы Admin, Organizer)';
  END IF;
  IF EXISTS (SELECT 1 FROM "Events" WHERE length("Title") > 200 OR length("Description") > 2000 OR length("Location") > 300) THEN
    problems := problems || E'\n- Events: Title > 200, Description > 2000 или Location > 300 символов';
  END IF;
  IF EXISTS (SELECT 1 FROM "Events" WHERE "TotalCapacity" NOT BETWEEN 1 AND 100000 OR "AvailableSeats" < 0 OR "AvailableSeats" > "TotalCapacity") THEN
    problems := problems || E'\n- Events: вместимость вне 1..100000 или недопустимое число свободных мест';
  END IF;
  IF EXISTS (SELECT 1 FROM "Events" WHERE "Status" NOT IN ('Published', 'Cancelled')) THEN
    problems := problems || E'\n- Events: недопустимый статус (допустимы Published, Cancelled)';
  END IF;
  IF EXISTS (SELECT 1 FROM "Participants" WHERE length("Name") > 200) THEN
    problems := problems || E'\n- Participants: Name > 200 символов';
  END IF;
  IF EXISTS (SELECT 1 FROM "Registrations" WHERE "Status" NOT IN ('Active', 'Cancelled')) THEN
    problems := problems || E'\n- Registrations: недопустимый статус (допустимы Active, Cancelled)';
  END IF;
  IF EXISTS (SELECT 1 FROM "Tickets" WHERE length("UniqueCode") > 64 OR "Status" NOT IN ('Active', 'Used', 'Cancelled')) THEN
    problems := problems || E'\n- Tickets: UniqueCode > 64 символов или недопустимый статус';
  END IF;
  IF problems <> '' THEN
    RAISE EXCEPTION 'Данные не соответствуют новым ограничениям:%', problems
      USING HINT = 'Исправьте перечисленные записи и запустите скрипт повторно. Изменения не применены.';
  END IF;
END $$;

-- Структура: новые столбцы, длины полей, CHECK-ограничения (повторный запуск безопасен)
ALTER TABLE "Accounts" ADD COLUMN IF NOT EXISTS "IsActive" boolean NOT NULL DEFAULT true;
ALTER TABLE "Accounts" ALTER COLUMN "IsActive" DROP DEFAULT;
ALTER TABLE "Accounts" ALTER COLUMN "Login" TYPE varchar(64), ALTER COLUMN "PasswordHash" TYPE varchar(256),
  ALTER COLUMN "DisplayName" TYPE varchar(200), ALTER COLUMN "Role" TYPE varchar(20);
ALTER TABLE "Events" ALTER COLUMN "Title" TYPE varchar(200), ALTER COLUMN "Description" TYPE varchar(2000),
  ALTER COLUMN "Location" TYPE varchar(300), ALTER COLUMN "Status" TYPE varchar(20);
ALTER TABLE "Participants" ALTER COLUMN "Name" TYPE varchar(200);
ALTER TABLE "Registrations" ALTER COLUMN "Status" TYPE varchar(20);
ALTER TABLE "Tickets" ALTER COLUMN "UniqueCode" TYPE varchar(64), ALTER COLUMN "Status" TYPE varchar(20);
ALTER TABLE "Accounts" DROP CONSTRAINT IF EXISTS "CK_Accounts_Role";
ALTER TABLE "Accounts" ADD CONSTRAINT "CK_Accounts_Role" CHECK ("Role" IN ('Admin','Organizer'));
ALTER TABLE "Events" DROP CONSTRAINT IF EXISTS "CK_Events_Capacity";
ALTER TABLE "Events" ADD CONSTRAINT "CK_Events_Capacity" CHECK ("TotalCapacity" BETWEEN 1 AND 100000);
ALTER TABLE "Events" DROP CONSTRAINT IF EXISTS "CK_Events_Seats";
ALTER TABLE "Events" ADD CONSTRAINT "CK_Events_Seats" CHECK ("AvailableSeats" >= 0 AND "AvailableSeats" <= "TotalCapacity");
ALTER TABLE "Events" DROP CONSTRAINT IF EXISTS "CK_Events_Status";
ALTER TABLE "Events" ADD CONSTRAINT "CK_Events_Status" CHECK ("Status" IN ('Published','Cancelled'));
ALTER TABLE "Registrations" DROP CONSTRAINT IF EXISTS "CK_Registrations_Status";
ALTER TABLE "Registrations" ADD CONSTRAINT "CK_Registrations_Status" CHECK ("Status" IN ('Active','Cancelled'));
ALTER TABLE "Tickets" DROP CONSTRAINT IF EXISTS "CK_Tickets_Status";
ALTER TABLE "Tickets" ADD CONSTRAINT "CK_Tickets_Status" CHECK ("Status" IN ('Active','Used','Cancelled'));
CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" ("MigrationId" varchar(150) NOT NULL PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
  SELECT '20261208125919_InitialCreate', '9.0.4' WHERE NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory");

-- Роль приложения (не суперпользователь): создаётся, если её нет; пароль задаётся из app_pass.
-- Роль становится владельцем базы, таблиц и последовательностей, чтобы приложение могло применять миграции.
SELECT format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE', :'app_user')
  WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_user') \gexec
SELECT format('ALTER ROLE %I WITH LOGIN PASSWORD %L', :'app_user', :'app_pass') \gexec
SELECT format('ALTER DATABASE %I OWNER TO %I', current_database(), :'app_user') \gexec
SELECT format('ALTER TABLE public.%I OWNER TO %I', tablename, :'app_user') FROM pg_tables WHERE schemaname = 'public' \gexec
SELECT format('ALTER SEQUENCE public.%I OWNER TO %I', sequencename, :'app_user') FROM pg_sequences WHERE schemaname = 'public' \gexec
SELECT format('GRANT USAGE, CREATE ON SCHEMA public TO %I', :'app_user') \gexec

-- Демонстрационные учётные записи прежней версии (admin/admin123, organizer/organizer123) имеют известные пароли.
-- organizer блокируется. admin блокируется, если есть другой активный администратор; иначе он остаётся
-- активным, и его пароль нужно сменить сразу после входа (кнопка «Пароль»). Разблокировка: «Пользователи».
UPDATE "Accounts" SET "IsActive" = false WHERE "Login" = 'organizer';
UPDATE "Accounts" a SET "IsActive" = false
  WHERE a."Login" = 'admin'
    AND EXISTS (SELECT 1 FROM "Accounts" o WHERE o."Role" = 'Admin' AND o."IsActive" AND o."Id" <> a."Id");

COMMIT;

-- Итог: количество записей после обновления (должно совпадать с исходным) и состояние учётных записей
SELECT (SELECT count(*) FROM "Events") AS events, (SELECT count(*) FROM "Participants") AS participants,
       (SELECT count(*) FROM "Registrations") AS registrations, (SELECT count(*) FROM "Tickets") AS tickets,
       (SELECT count(*) FROM "Accounts") AS accounts;
SELECT "Login", "Role", "IsActive" FROM "Accounts" ORDER BY "Login";
