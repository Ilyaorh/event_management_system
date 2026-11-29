# Афиша

Настольное приложение на WPF для учёта мероприятий: создание мероприятий, участники, регистрации, QR-билеты и отметка о проходе. Данные хранятся в PostgreSQL.

![Обзор](docs/img/app/02_obzor.png)

## Возможности

- Вход по логину и паролю, две роли: администратор и организатор.
- Мероприятия: создание, просмотр заполненности, отмена.
- Участники: список и добавление.
- Регистрации: запись участника на мероприятие с проверкой свободных мест и повторов, отмена с возвратом места.
- Билеты: выпуск билета с уникальным кодом и QR, отметка о проходе по коду. Повторный проход не проходит.
- Обзор: открытые мероприятия, заполнение зала, последние регистрации.
- Пользователи: учётные записи сотрудников, доступны администратору.

## Технологии

- C# и .NET 9
- WPF, тёмная тема
- PostgreSQL 16, Npgsql и Entity Framework Core
- xUnit для тестов

## Запуск

Нужны Git, .NET SDK 9 и PostgreSQL. Базу проще всего поднять через Docker:

```bash
docker compose up -d db
```

```bash
git clone https://github.com/Ilyaorh/event_management_system.git
cd event_management_system
dotnet restore
dotnet test
dotnet run --project src/EventManagement.Desktop
```

Строка подключения лежит в `src/EventManagement.Desktop/appsettings.json`. База и таблицы создаются при первом запуске, начальные данные добавляются автоматически.

Вход при первом запуске: логин `admin`, пароль `admin123`.

## Запуск через Docker

Одной командой поднимаются PostgreSQL и HTTP API:

```bash
docker compose up -d --build
curl http://127.0.0.1:5090/health
```

WPF-приложение работает только в Windows и запускается отдельно через `dotnet run`, подключаясь к базе из контейнера.

## Структура

| Папка | Назначение |
|---|---|
| `src/EventManagement.Core` | Бизнес-логика и работа с базой |
| `src/EventManagement.Desktop` | WPF-приложение |
| `src/EventManagement.Api` | Учебный HTTP API поверх тех же сервисов |
| `Dockerfile`, `docker-compose.yml` | PostgreSQL и API в контейнерах |
| `tests` | Тесты на PostgreSQL |
| `docs` | Документация и отчёты по этапам |

![Архитектура](docs/img/architecture.png)

![Схема базы данных](docs/img/er.png)

## Скриншоты

| | |
|---|---|
| ![Вход](docs/img/app/01_vhod.png) | ![Мероприятия](docs/img/app/03_meropriyatiya.png) |
| ![Участники](docs/img/app/04_uchastniki.png) | ![Регистрации](docs/img/app/05_registracii.png) |
| ![Проход](docs/img/app/06_prohod.png) | ![Пользователи](docs/img/app/07_polzovateli.png) |

## Документация

- [Описание API](docs/api.md)
- [Архитектура](docs/25_plan_realisatsii.md)
- [Правила Git](docs/version-control.md)

## Отчёты по этапам

1. [Артефакты и протоколы](docs/stages/01-artifacts.md)
2. [Контроль версий](docs/stages/02-version-control.md)
3. [Интеграция модулей](docs/stages/03-integration.md)
4. [Отладка](docs/stages/04-debugging.md)
5. [Инспекция кода](docs/stages/05-inspection.md)
