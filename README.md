# Афиша

![build](https://github.com/Ilyaorh/event_management_system/actions/workflows/build.yml/badge.svg)

Настольное приложение на WPF для учёта мероприятий: создание мероприятий, участники, регистрации, QR-билеты и отметка о проходе. Данные хранятся в PostgreSQL.

![Обзор](docs/img/app/02_obzor.png)

## Возможности

- Вход по логину и паролю, две роли: администратор и организатор. Смена своего пароля, сброс пароля и блокировка сотрудников администратором.
- Мероприятия: создание, редактирование (вместимость не ниже числа записанных), просмотр заполненности, отмена администратором (регистрации и неиспользованные билеты отменяются в одной транзакции).
- Участники: список, добавление и поиск по имени.
- Регистрации: запись участника на мероприятие с проверкой свободных мест и повторов, отмена с возвратом места.
- Билеты: выпуск билета с уникальным кодом и QR, отметка о проходе по коду только в окне «за 2 часа до начала — 12 часов после начала», для активной регистрации и неотменённого мероприятия. Повторный проход не проходит.
- Обзор: открытые мероприятия, заполнение зала, последние регистрации.
- Отчёты: регистрации и проход по мероприятию, выгрузка в CSV.
- Пользователи: учётные записи сотрудников, доступны администратору.

## Технологии

- C# и .NET 9
- WPF, тёмная тема
- PostgreSQL 16, Npgsql и Entity Framework Core
- xUnit для тестов

## Запуск

Полная пошаговая инструкция (чистый компьютер, готовая сборка, отдельный PostgreSQL, ошибки установки): [docs/14_quickstart.md](docs/14_quickstart.md).

Коротко. Нужны Git, .NET SDK 9, Docker Desktop (или установленный PostgreSQL 16), для WPF-приложения — Windows 10/11.

```bash
git clone https://github.com/Ilyaorh/event_management_system.git
cd event_management_system
cp .env.example .env        # в Windows PowerShell: Copy-Item .env.example .env
# откройте .env и задайте свои пароли (POSTGRES_PASSWORD, APP_DB_PASSWORD, API_KEY)
docker compose up -d db
dotnet restore
dotnet test                 # нужен TEST_DB_SERVER, см. .env.example
```

Запуск WPF-приложения (Windows), строка подключения берётся из переменной окружения `EVENTS_DB` (пример в `.env.example`):

```powershell
$env:EVENTS_DB = "Host=localhost;Port=5432;Database=event_management;Username=event_app;Password=<APP_DB_PASSWORD>"
dotnet run --project src/EventManagement.Desktop
```

Схема базы создаётся миграциями EF Core при первом запуске. Учётных записей и демо-данных по умолчанию нет: при первом запуске приложение предложит создать администратора со своим паролем.

## Запуск через Docker

Поднимаются PostgreSQL (без доступа по сети, только `127.0.0.1`) и HTTP API с ключом:

```bash
docker compose up -d --build
curl http://127.0.0.1:5090/health
curl -H "X-Api-Key: <API_KEY>" http://127.0.0.1:5090/api/events
```

WPF-приложение работает только в Windows и подключается к базе из контейнера под учётной записью `event_app`. Модель безопасности: [docs/26_security.md](docs/26_security.md).

## Структура

| Папка | Назначение |
|---|---|
| `src/EventManagement.Core` | Бизнес-логика и работа с базой |
| `src/EventManagement.Desktop` | WPF-приложение |
| `src/EventManagement.Api` | Учебный HTTP API поверх тех же сервисов |
| `Dockerfile`, `docker-compose.yml`, `.env.example` | PostgreSQL и API в контейнерах, пример настроек |
| `db` | Инициализация роли приложения, скрипт обновления старой базы |
| `scripts` | Резервное копирование, публикация сборки |
| `tests` | Тесты на PostgreSQL |
| `docs` | Документация и отчёты по этапам |

## Диаграммы

Исходники лежат в `docs/diagrams` и открываются в draw.io.

![Архитектура](docs/img/architecture.png)

![Схема базы данных](docs/img/er.png)

![Варианты использования](docs/img/usecase.png)

![Запись на мероприятие](docs/img/sequence_registration.png)

## Скриншоты

| | |
|---|---|
| ![Вход](docs/img/app/01_vhod.png) | ![Обзор](docs/img/app/02_obzor.png) |
| ![Мероприятия](docs/img/app/03_meropriyatiya.png) | ![Новое мероприятие](docs/img/app/03c_novoe.png) |
| ![Запись участника](docs/img/app/03b_zapis.png) | ![Участники](docs/img/app/04_uchastniki.png) |
| ![Регистрации](docs/img/app/05_registracii.png) | ![Билет](docs/img/app/05a_bilet.png) |
| ![Проход](docs/img/app/06_prohod.png) | ![Проход отмечен](docs/img/app/06b_prohod_ok.png) |
| ![Отчёты](docs/img/app/08_otchety.png) | ![Пользователи](docs/img/app/07_polzovateli.png) |

Подробно по каждому экрану в [руководстве пользователя](docs/user_guide.md).

## Документация

- [Руководство пользователя](docs/user_guide.md)
- [База данных](docs/database.md)
- [Описание API](docs/api.md)
- [Установка и развёртывание](docs/14_quickstart.md)
- [Модель безопасности](docs/26_security.md)
- [Соответствие требований и реализации](docs/27_requirements_traceability.md)
- [Тестирование](docs/15_testing.md)
- [Архитектура](docs/25_plan_realisatsii.md)
- [Правила Git](docs/version-control.md)

## Отчёты по этапам

1. [Артефакты и протоколы](docs/stages/01-artifacts.md)
2. [Контроль версий](docs/stages/02-version-control.md)
3. [Интеграция модулей](docs/stages/03-integration.md)
4. [Отладка](docs/stages/04-debugging.md)
5. [Инспекция кода](docs/stages/05-inspection.md)

## Лицензия

MIT, см. [LICENSE](LICENSE).
