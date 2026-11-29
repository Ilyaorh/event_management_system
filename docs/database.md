# База данных

Приложение работает с PostgreSQL 16, база `event_management`. Таблицы создаются через Entity Framework Core при первом запуске, начальные данные добавляет `DatabaseInitializer`. Скриншоты ниже сделаны в pgAdmin 4.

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
