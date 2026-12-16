# Event Manager

Учебный проект на ASP.NET Core (.NET 10). Каждый сервис запускается отдельно и хранит данные в своей базе PostgreSQL.

| Сервис | Назначение | База | Порт HTTP |
|---|---|---|---|
| Users/Auth | Регистрация, вход, выдача JWT | `event_manager_users` | 5239 |
| Events | CRUD мероприятий, поиск, страницы и учёт свободных мест | `event_manager_events` | 5240 |
| Bookings | Создание, просмотр, отмена и фоновое подтверждение броней | `event_manager_bookings` | 5241 |

В `Services` у каждого сервиса есть проекты Domain, Application, Infrastructure и Api (Presentation). Миграции находятся в `Infrastructure/DataAccess/Migrations`. В `EventManager.Contracts` находятся общий контракт `BookingConfirmed` и имя топика Kafka.

## Запуск

Запустите Docker с поддержкой Compose и создайте `.env` в корне репозитория. Задайте `JWT_SIGNING_KEY_BASE64` (не менее 32 случайных байт в Base64) и `EVENT_MANAGER_DB_PASSWORD` (случайный пароль в Base64). Сохраните файл для следующих запусков.

Выполните `docker compose up` из корня репозитория. Compose поднимет ZooKeeper, Kafka, Redis, три базы PostgreSQL и три API. Events подключается к Redis по адресу `redis:6379` внутри сети Compose и может запуститься без него. Swagger доступен по адресу `http://localhost:<порт>/swagger` на портах из таблицы. Для остановки с сохранением данных выполните `docker compose down`.

### Запуск без Docker

Из корня репозитория выполните `dotnet build event-manager.slnx`. Для запуска нужны PostgreSQL, Kafka и настройки из `appsettings.json` соответствующего API. Строки подключения можно переопределить через `ConnectionStrings__UsersConnection`, `ConnectionStrings__EventsConnection` и `ConnectionStrings__BookingsConnection`. Events и Bookings по умолчанию подключаются к Kafka по `localhost:9092`. Другой адрес можно задать обоим сервисам через `Kafka__BootstrapServers`.

Перед запуском задайте один и тот же случайный ключ длиной не менее 32 байт в Base64 для всех трёх API через переменную окружения `Jwt__SigningKeyBase64` или пользовательский секрет `Jwt:SigningKeyBase64` каждого проекта. Значения `Jwt:Issuer` и `Jwt:Audience` также должны совпадать. Токен выдаёт Users по `POST /auth/login`. В Swagger каждого сервиса вставьте его в поле **Authorize** без префикса `Bearer`.

В отдельных терминалах выполните:

```powershell
dotnet run --project Services/Users/EventManager.Users.Api
dotnet run --project Services/Events/EventManager.Events.Api
dotnet run --project Services/Bookings/EventManager.Bookings.Api
```

Каждый API при запуске применяет свои миграции. Swagger доступен по пути `/swagger` на порту сервиса. Для создания контейнерного образа используйте Dockerfile сервиса с корнем репозитория в качестве контекста сборки.

### Администратор

`POST /auth/register` создаёт учётную запись с ролью `User`. Для создания администратора при запуске Compose задайте в `.env` свободный логин `BOOTSTRAP_ADMIN_LOGIN` и пароль `BOOTSTRAP_ADMIN_PASSWORD` от 8 символов. При запуске без Docker задайте для Users `BootstrapAdmin__Login` и `BootstrapAdmin__Password`. Затем войдите через `POST /auth/login`.

## Тесты

Из корня репозитория выполните `dotnet test --solution event-manager.slnx` с .NET SDK 10. Для интеграционных тестов запустите Docker. Testcontainers сам поднимет временные базы PostgreSQL.

## Кеширование в Events

Events использует Redis по схеме Cache-Aside. При промахе сервис читает данные из PostgreSQL и сохраняет результат в кеше. Сроки заданы в разделе `EventCache` файла `appsettings.json`.

- `GET /events/{id}` кеширует карточку по ключу `event:{id}` на 30 секунд. Повторные просмотры не нагружают базу, а короткий TTL ограничивает срок хранения устаревшего остатка мест.
- `GET /events/top` кеширует топ-10 по доле проданных мест, включая пустой список, по ключу `events:top10` на 60 секунд. Для рейтинга допустима минутная задержка, поэтому сервис пересчитывает его при следующем промахе после истечения TTL. Записи через API и Kafka рейтинг не сбрасывают.

При создании, изменении и удалении мероприятия через API сервис сначала сохраняет изменения в PostgreSQL, затем удаляет ключ карточки. Обработчик Kafka `BookingConfirmed` удаляет ключ только после сохранения нового остатка мест. Повторные и пропущенные сообщения кеш не меняют.

Удаление проще обновления при записи. API и обработчику Kafka достаточно знать идентификатор мероприятия. При следующем промахе `GET` заново заполнит кеш, если мероприятие существует.

При потере связи с Redis или тайм-ауте сервис пишет предупреждение и продолжает работать с PostgreSQL. Если удалить ключ не удалось, старая карточка может оставаться в кеше до истечения TTL.

## Бронирование

Запрос `POST /events/{id}/book` принимает сервис Bookings. Он сохраняет идентификаторы мероприятия и пользователя из запроса и JWT соответственно. У пользователя может быть до 10 активных броней. Владелец и администратор могут получить или отменить бронь по пути `/bookings/{id}`.

Фоновый обработчик Bookings переводит бронь из `Pending` в `Confirmed`, сохраняет этот статус в своей базе и затем публикует `BookingConfirmed` в топик Kafka `booking-confirmed` с идентификатором мероприятия в качестве ключа. Events подписан на топик и уменьшает остаток в своей базе, если мероприятие существует и мест хватает. Повторное сообщение по той же брони не списывает места снова. Для обновления остатка сервисы обмениваются сообщением через Kafka без прямого HTTP-вызова.
Если после сохранения `Confirmed` сообщение не попадёт в Kafka, бронь останется подтверждённой, место в Events останется свободным, а автоматической повторной публикации не будет.
