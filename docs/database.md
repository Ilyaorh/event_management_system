# База данных

Приложение работает с PostgreSQL 16, база `event_management`. Схема создаётся миграциями Entity Framework Core (`src/EventManagement.Core/Migrations`), которые применяются при запуске. Демонстрационные данные добавляются только при `EVENTS_SEED_DEMO=true`. Скриншоты ниже сделаны в pgAdmin 4.

![Схема в pgAdmin](img/db/erd.png)

Все первичные ключи имеют тип `uuid`. Связи сделаны с `ON DELETE RESTRICT`: удалить мероприятие или участника, на которых есть регистрации, нельзя. Вместо удаления меняется статус.

## Events

Мероприятия: название, описание, дата начала, место, сколько мест всего и сколько свободно. Статус `Published` или `Cancelled`.

Свободные места уменьшаются при записи и возвращаются при отмене регистрации. Записаться можно только на опубликованное мероприятие, где ещё есть места.

![Столбцы Events](img/db/cols_Events.png)

![Данные Events](img/db/data_Events.png)

## Participants

Участники мероприятий, хранится имя и фамилия.

![Столбцы Participants](img/db/cols_Participants.png)

![Данные Participants](img/db/data_Participants.png)

## Registrations

Запись участника на мероприятие. `EventId` ссылается на `Events`, `UserId` на `Participants`. Статус `Active` или `Cancelled`.

Уникальный индекс по паре `EventId` и `UserId` действует только для активных записей. Поэтому дважды записаться нельзя, а после отмены можно записаться снова.

![Столбцы Registrations](img/db/cols_Registrations.png)

![Данные Registrations](img/db/data_Registrations.png)

## Tickets

Билеты. На одну регистрацию выпускается один билет, поэтому `RegistrationId` уникальный. `UniqueCode` тоже уникальный, по нему строится QR и отмечается проход. Статус `Active`, после прохода `Used`.

![Столбцы Tickets](img/db/cols_Tickets.png)

![Данные Tickets](img/db/data_Tickets.png)

## Accounts

Учётные записи сотрудников, которые работают в приложении. Логин уникальный, роль `Admin` или `Organizer`. Пароль в открытом виде не хранится, в `PasswordHash` лежит хэш PBKDF2 SHA-256 с солью.

![Столбцы Accounts](img/db/cols_Accounts.png)

![Данные Accounts](img/db/data_Accounts.png)

## Ограничения целостности (актуально)

| Таблица | Ограничение |
|---|---|
| Events | `TotalCapacity BETWEEN 1 AND 100000`; `AvailableSeats >= 0 AND <= TotalCapacity`; `Status IN ('Published','Cancelled')`; длины: Title 200, Description 2000, Location 300 |
| Registrations | `Status IN ('Active','Cancelled')`; уникальность активной пары (EventId, UserId) |
| Tickets | `Status IN ('Active','Used','Cancelled')`; уникальны RegistrationId и UniqueCode (64) |
| Accounts | `Role IN ('Admin','Organizer')`; уникальный Login (64); `IsActive` — признак блокировки; PasswordHash — PBKDF2 с солью |
| Participants | Name до 200 символов |

Внешние ключи `ON DELETE RESTRICT`. Миграции, обновление старой базы и резервное копирование: [14_quickstart.md](14_quickstart.md), разделы 14.9–14.10.