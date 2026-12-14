# 14. Инструкция установки, сборки и запуска

Документ описывает три сценария: разработка, запуск с Docker и установка готовой сборки у пользователя. Команды в блоках `powershell` рассчитаны на Windows PowerShell 5.1 и PowerShell 7.

## 14.1. Требования

| Компонент | Версия | Где нужен |
|---|---|---|
| ОС для WPF-приложения | Windows 10 / 11 (x64). WPF в Linux и macOS не запускается | пользователь, разработчик |
| .NET SDK | 9.0 | только для сборки и тестов |
| .NET Desktop Runtime | 9.0 | только если сборка не `self-contained` |
| PostgreSQL | 16 (через Docker или установленный) | всегда |
| Docker Desktop | актуальный | вариант с контейнером |
| Git | любой актуальный | клонирование |

Установка на чистом Windows (PowerShell от администратора):

```powershell
winget install --id Git.Git -e
winget install --id Microsoft.DotNet.SDK.9 -e
winget install --id Docker.DockerDesktop -e   # или: winget install --id PostgreSQL.PostgreSQL.16 -e
```

После установки перезапустите терминал. Docker Desktop при первом запуске может попросить включить WSL 2 и перезагрузить компьютер. Проверка:

```powershell
git --version
dotnet --list-sdks     # должна быть строка 9.0.x
docker version
```

## 14.2. Получение проекта и настройка

```powershell
git clone https://github.com/Ilyaorh/event_management_system.git
cd event_management_system
Copy-Item .env.example .env
notepad .env
```

В `.env` задайте свои значения: `POSTGRES_PASSWORD`, `APP_DB_PASSWORD`, `API_KEY` (не короче 16 символов) и тот же пароль в строке `EVENTS_DB`. Не используйте в паролях символы `;`, `'`, `"` и `$`: они ломают строку подключения и подстановку в Docker Compose. Файл `.env` в репозиторий не попадает. Пароли приложения не хранятся в исходном коде.

## 14.3. Вариант A: PostgreSQL в Docker

```powershell
docker compose up -d db
docker compose ps      # статус db должен быть healthy
```

При первом создании тома скрипт `db/init/01_app_role.sh` создаёт роль `event_app` (не суперпользователь), владельца базы `event_management`. Порт 5432 доступен только с этого компьютера. Важно: скрипт выполняется только один раз. Если потом поменять `APP_DB_PASSWORD` в `.env`, измените пароль роли командой из п. 14.11, а не удалением тома.

## 14.4. Вариант B: отдельно установленный PostgreSQL

1. Установите PostgreSQL 16, запомните пароль пользователя `postgres`.
2. Создайте роль и базу (psql от имени `postgres`):

```sql
CREATE ROLE event_app LOGIN PASSWORD '<ваш-пароль>' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE event_management OWNER event_app;
```

3. В `pg_hba.conf` для адреса `127.0.0.1/32` должен стоять метод `scram-sha-256` (не `trust`), после изменения перезапустите службу PostgreSQL.

## 14.5. Сборка, тесты, запуск WPF (разработка)

```powershell
dotnet restore
dotnet build
$env:TEST_DB_SERVER = "Host=localhost;Port=5432;Username=postgres;Password=<POSTGRES_PASSWORD>"
dotnet test
$env:EVENTS_DB = "Host=localhost;Port=5432;Database=event_management;Username=event_app;Password=<APP_DB_PASSWORD>"
dotnet run --project src/EventManagement.Desktop
```

Параметры подключения читаются в порядке: переменная `EVENTS_DB` → `appsettings.local.json` рядом с программой → `appsettings.json` (без пароля) + пароль из `EVENTS_DB_PASSWORD`. Менять исходный код не требуется.

## 14.6. Первая настройка администратора

При первом запуске, если в базе нет учётных записей, приложение показывает окно «Первая настройка»: введите логин, имя и свой пароль (от 8 символов, буквы и цифры). Заранее известных паролей нет. Для автоматизации можно задать `EVENTS_ADMIN_LOGIN` и `EVENTS_ADMIN_PASSWORD` до первого запуска. Демонстрационные данные добавляются только при `EVENTS_SEED_DEMO=true`.

## 14.7. HTTP API (если нужен)

```powershell
docker compose up -d --build
curl.exe http://127.0.0.1:5090/health
curl.exe -H "X-Api-Key: <API_KEY>" http://127.0.0.1:5090/api/events
# или без curl:
Invoke-RestMethod http://127.0.0.1:5090/health
Invoke-RestMethod -Headers @{ "X-Api-Key" = "<API_KEY>" } http://127.0.0.1:5090/api/events
```

В Windows PowerShell 5.1 команда `curl` является псевдонимом `Invoke-WebRequest` и не принимает ключ `-H`, поэтому нужно писать `curl.exe`. Без заголовка `X-Api-Key` все маршруты `/api/*` возвращают 401. Подробности: [api.md](api.md).

## 14.8. Публикация готовой сборки и установка у пользователя

На компьютере разработчика (Windows):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

Скрипт проверяет результат `dotnet publish`: при ошибке он завершается с ненулевым кодом и не пишет «Готово». Результат: папка `publish\EventManagement` (самодостаточная, .NET на компьютере пользователя не нужен). Скопируйте её пользователю и:

1. создайте рядом с `EventManagement.exe` файл `appsettings.local.json`:

```json
{ "ConnectionString": "Host=<адрес-сервера>;Port=5432;Database=event_management;Username=event_app;Password=<пароль>" }
```

2. запустите `EventManagement.exe`; при первом запуске создайте администратора (п. 14.6).

Сервер PostgreSQL должен быть доступен с компьютера пользователя; при работе по сети включите TLS (`SSL Mode=Require` в строке подключения).

## 14.9. Обновление базы и миграции

Схема управляется миграциями EF Core; приложение применяет их при запуске. Создание новой миграции после изменения сущностей:

```powershell
dotnet tool install --global dotnet-ef --version 9.0.4
$env:EVENTS_DB = "Host=localhost;Database=event_management;Username=event_app;Password=<APP_DB_PASSWORD>"
dotnet ef migrations add ИмяМиграции --project src/EventManagement.Core -o Migrations
dotnet ef database update --project src/EventManagement.Core
```

### Переход со старой версии (база без миграций)

Если база была создана старой версией (до миграций, без роли `event_app`), выполните один раз `db/upgrade_from_ensurecreated.sql`. Скрипт:

- сначала проверяет данные на новые ограничения длины и CHECK и при нарушениях останавливается со списком проблем, ничего не меняя;
- добавляет недостающие столбцы и ограничения и регистрирует начальную миграцию;
- создаёт роль `event_app` (или задаёт ей новый пароль) и делает её владельцем базы, таблиц и последовательностей;
- блокирует демонстрационные учётные записи `organizer` и `admin` с известными паролями (`admin` — только если есть другой активный администратор);
- в конце выводит количество записей и список учётных записей для сверки.

Все изменения идут в одной транзакции, повторный запуск безопасен. Порядок (PostgreSQL в Docker):

```powershell
# 1. резервная копия (см. п. 14.10)
docker exec event_management_db pg_dump -U postgres -Fc -f /tmp/backup.dump event_management
docker cp event_management_db:/tmp/backup.dump .\backup.dump
# 2. обновление; app_pass = APP_DB_PASSWORD из .env
docker cp db\upgrade_from_ensurecreated.sql event_management_db:/tmp/upgrade.sql
docker exec event_management_db psql -U postgres -d event_management -v app_user=event_app -v app_pass=<APP_DB_PASSWORD> -f /tmp/upgrade.sql
# 3. запустите приложение: оно применит оставшиеся миграции
```

Без Docker: `psql -U postgres -d event_management -v app_user=event_app -v app_pass=<APP_DB_PASSWORD> -f db/upgrade_from_ensurecreated.sql`.

После обновления войдите под своим администратором. Если активным остался только демонстрационный `admin`, сразу смените его пароль (кнопка «Пароль»), создайте личные учётные записи сотрудников и заблокируйте `admin` в разделе «Пользователи».

## 14.10. Резервное копирование и восстановление

Windows PowerShell (Docker). Файл копируется через `docker cp`: перенаправление `>` в PowerShell 5.1 перекодирует данные и портит дамп, а оператор `<` в PowerShell не поддерживается.

```powershell
# копия
docker exec event_management_db pg_dump -U postgres -Fc -f /tmp/backup.dump event_management
docker cp event_management_db:/tmp/backup.dump .\backup.dump
# восстановление (остановите приложение и API)
docker compose stop api
docker cp .\backup.dump event_management_db:/tmp/backup.dump
docker exec event_management_db pg_restore -U postgres -d event_management --clean --if-exists /tmp/backup.dump
docker compose start api
```

Linux / macOS / Git Bash: `./scripts/backup.sh backup.dump` и `docker exec -i event_management_db pg_restore -U postgres -d event_management --clean --if-exists < backup.dump`.

Без Docker: `pg_dump -U postgres -Fc -f backup.dump event_management` и `pg_restore -U postgres -d event_management --clean --if-exists backup.dump`.

Проверка восстановления: сравните количество записей до и после:

```powershell
docker exec event_management_db psql -U postgres -d event_management -c 'SELECT (SELECT count(*) FROM "Events") AS events, (SELECT count(*) FROM "Registrations") AS registrations, (SELECT count(*) FROM "Tickets") AS tickets;'
```

## 14.11. Типичные ошибки

| Симптом | Причина и решение |
|---|---|
| «База данных недоступна» при запуске | PostgreSQL не запущен или неверная строка подключения. Проверьте `docker compose ps`, значение `EVENTS_DB`, порт 5432 |
| `password authentication failed` | Пароль в `EVENTS_DB` не совпадает с паролем роли. Роль создаётся только при первом создании тома, поэтому после смены `APP_DB_PASSWORD` в `.env` задайте новый пароль роли без удаления данных: `docker exec -it event_management_db psql -U postgres -c "ALTER ROLE event_app WITH PASSWORD '<новый-пароль>'"`, затем `docker compose up -d api`. `docker compose down -v` удаляет все данные и для этого не нужен |
| Не подходит пароль `postgres` | `POSTGRES_PASSWORD` тоже применяется только при создании тома. Смена изнутри контейнера (локальное подключение без пароля): `docker exec -it event_management_db psql -U postgres -c "ALTER ROLE postgres WITH PASSWORD '<новый-пароль>'"` |
| `no password supplied` | В строке подключения нет `Password=` и не задан `EVENTS_DB_PASSWORD` |
| `compose`: «Задайте ... в .env» | Не создан `.env` из `.env.example` |
| `curl`: «Не удается привязать параметр Headers» | В Windows PowerShell пишите `curl.exe` или используйте `Invoke-RestMethod` (п. 14.7) |
| `publish.ps1` пишет «Ошибка: dotnet publish ...» | Сборка не создана; исправьте ошибку из вывода выше и запустите скрипт повторно |
| `dotnet` не найден | Установите .NET SDK 9 и перезапустите терминал |
| Сборка WPF на Linux/macOS | WPF работает только в Windows; ядро и тесты собираются везде |
| Порт 5432 занят | Остановите другой PostgreSQL или смените порт в `docker-compose.yml` |
| Приложение не запускается у пользователя | Нет `appsettings.local.json` или сервер БД недоступен; журнал: `%LOCALAPPDATA%\EventManagement\logs` |
