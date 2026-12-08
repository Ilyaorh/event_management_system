# 14. Инструкция установки, сборки и запуска

Документ описывает три сценария: разработка, запуск с Docker и установка готовой сборки у пользователя.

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

После установки перезапустите терминал.

## 14.2. Получение проекта и настройка

```powershell
git clone https://github.com/Ilyaorh/event_management_system.git
cd event_management_system
Copy-Item .env.example .env
```

Откройте `.env` и задайте свои значения: `POSTGRES_PASSWORD`, `APP_DB_PASSWORD`, `API_KEY` (не короче 16 символов). Файл `.env` в репозиторий не попадает. Пароли приложения не хранятся в исходном коде.

## 14.3. Вариант A: PostgreSQL в Docker

```powershell
docker compose up -d db
docker compose ps      # статус db должен быть healthy
```

При первом создании тома скрипт `db/init/01_app_role.sh` создаёт роль `event_app` (не суперпользователь), владельца базы `event_management`. Порт 5432 доступен только с этого компьютера.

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
curl http://127.0.0.1:5090/health
curl -H "X-Api-Key: <API_KEY>" http://127.0.0.1:5090/api/events
```

Без заголовка `X-Api-Key` все маршруты `/api/*` возвращают 401. Подробности: [api.md](api.md).

## 14.8. Публикация готовой сборки и установка у пользователя

На компьютере разработчика (Windows):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

Результат: папка `publish\EventManagement` (самодостаточная, .NET на компьютере пользователя не нужен). Скопируйте её пользователю и:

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

Если база была создана старой версией (до миграций), один раз выполните `db/upgrade_from_ensurecreated.sql` (он добавляет недостающие столбцы и ограничения и регистрирует начальную миграцию без потери данных).

## 14.10. Резервное копирование и восстановление

```bash
./scripts/backup.sh backup.dump                       # копия (контейнер event_management_db)
docker exec -i event_management_db pg_restore -U postgres -c -d event_management < backup.dump
```

Без Docker: `pg_dump -Fc -U postgres event_management > backup.dump` и `pg_restore -c -U postgres -d event_management backup.dump`.

## 14.11. Типичные ошибки

| Симптом | Причина и решение |
|---|---|
| «База данных недоступна» при запуске | PostgreSQL не запущен или неверная строка подключения. Проверьте `docker compose ps`, значение `EVENTS_DB`, порт 5432 |
| `password authentication failed` | Пароль в `EVENTS_DB` не совпадает с `APP_DB_PASSWORD`. Роль создаётся только при первом создании тома; чтобы пересоздать: `docker compose down -v` (данные будут удалены) |
| `no password supplied` | В строке подключения нет `Password=` и не задан `EVENTS_DB_PASSWORD` |
| `compose`: «Задайте ... в .env» | Не создан `.env` из `.env.example` |
| `dotnet` не найден | Установите .NET SDK 9 и перезапустите терминал |
| Сборка WPF на Linux/macOS | WPF работает только в Windows; ядро и тесты собираются везде |
| Порт 5432 занят | Остановите другой PostgreSQL или смените порт в `docker-compose.yml` |
| Приложение не запускается у пользователя | Нет `appsettings.local.json` или сервер БД недоступен; журнал: `%LOCALAPPDATA%\EventManagement\logs` |
