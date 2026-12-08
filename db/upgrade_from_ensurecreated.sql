-- Обновление базы, созданной старой версией (EnsureCreated, до внедрения миграций), без потери данных.
-- Перед запуском сделайте резервную копию:  pg_dump -Fc -U postgres event_management > backup.dump
-- Запуск:  psql -U postgres -d event_management -f db/upgrade_from_ensurecreated.sql
-- После этого приложение видит базу как созданную миграцией InitialCreate и дальше обновляет её штатно.
BEGIN;
ALTER TABLE "Accounts" ADD COLUMN IF NOT EXISTS "IsActive" boolean NOT NULL DEFAULT true;
ALTER TABLE "Accounts" ALTER COLUMN "IsActive" DROP DEFAULT;
ALTER TABLE "Accounts" ALTER COLUMN "Login" TYPE varchar(64), ALTER COLUMN "PasswordHash" TYPE varchar(256),
  ALTER COLUMN "DisplayName" TYPE varchar(200), ALTER COLUMN "Role" TYPE varchar(20);
ALTER TABLE "Events" ALTER COLUMN "Title" TYPE varchar(200), ALTER COLUMN "Description" TYPE varchar(2000),
  ALTER COLUMN "Location" TYPE varchar(300), ALTER COLUMN "Status" TYPE varchar(20);
ALTER TABLE "Participants" ALTER COLUMN "Name" TYPE varchar(200);
ALTER TABLE "Registrations" ALTER COLUMN "Status" TYPE varchar(20);
ALTER TABLE "Tickets" ALTER COLUMN "UniqueCode" TYPE varchar(64), ALTER COLUMN "Status" TYPE varchar(20);
ALTER TABLE "Accounts" ADD CONSTRAINT "CK_Accounts_Role" CHECK ("Role" IN ('Admin','Organizer'));
ALTER TABLE "Events" ADD CONSTRAINT "CK_Events_Capacity" CHECK ("TotalCapacity" BETWEEN 1 AND 100000);
ALTER TABLE "Events" ADD CONSTRAINT "CK_Events_Seats" CHECK ("AvailableSeats" >= 0 AND "AvailableSeats" <= "TotalCapacity");
ALTER TABLE "Events" ADD CONSTRAINT "CK_Events_Status" CHECK ("Status" IN ('Published','Cancelled'));
ALTER TABLE "Registrations" ADD CONSTRAINT "CK_Registrations_Status" CHECK ("Status" IN ('Active','Cancelled'));
ALTER TABLE "Tickets" ADD CONSTRAINT "CK_Tickets_Status" CHECK ("Status" IN ('Active','Used','Cancelled'));
CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" ("MigrationId" varchar(150) NOT NULL PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
  SELECT '20261208125919_InitialCreate', '9.0.4' WHERE NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory");
COMMIT;
-- Старые демонстрационные учётные записи (admin/admin123, organizer/organizer123) после обновления смените
-- в приложении (кнопка «Пароль» или «Пользователи → Сбросить пароль») либо заблокируйте.
