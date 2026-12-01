# Event Manager

Учебный проект на ASP.NET Core (.NET 10). Каждый сервис запускается отдельно и хранит данные в своей базе PostgreSQL.

| Сервис | Назначение | База | Порт HTTP |
|---|---|---|---|
| Users/Auth | Регистрация, вход, выдача JWT | `event_manager_users` | 5239 |
| Events | CRUD мероприятий, поиск, страницы и учёт свободных мест | `event_manager_events` | 5240 |
| Bookings | Создание, просмотр, отмена и фоновое подтверждение броней | `event_manager_bookings` | 5241 |

В `Services` у каждого сервиса есть проекты Domain, Application, Infrastructure и Api (Presentation). Миграции находятся в `Infrastructure/DataAccess/Migrations`. В `EventManager.Contracts` находятся общий контракт `BookingConfirmed` и имя топика Kafka.

## Запуск

Из корня репозитория выполните `dotnet build event-manager.slnx`. Для запуска нужны PostgreSQL и настройки из `appsettings.json` соответствующего API. Строки подключения можно переопределить через `ConnectionStrings__UsersConnection`, `ConnectionStrings__EventsConnection` и `ConnectionStrings__BookingsConnection`.

Перед запуском задайте один и тот же случайный ключ длиной не менее 32 байт в Base64 для всех трёх API через переменную окружения `Jwt__SigningKeyBase64` или пользовательский секрет `Jwt:SigningKeyBase64` каждого проекта. Значения `Jwt:Issuer` и `Jwt:Audience` также должны совпадать. Токен выдаёт Users по `POST /auth/login`. В Swagger каждого сервиса вставьте его в поле **Authorize** без префикса `Bearer`.

В отдельных терминалах выполните:

```powershell
dotnet run --project Services/Users/EventManager.Users.Api
dotnet run --project Services/Events/EventManager.Events.Api
dotnet run --project Services/Bookings/EventManager.Bookings.Api
```

Каждый API при запуске применяет свои миграции. Swagger доступен по пути `/swagger` на порту сервиса. Для создания контейнерного образа используйте Dockerfile сервиса с корнем репозитория в качестве контекста сборки.

## Бронирование

Запрос `POST /events/{id}/book` принимает сервис Bookings. Он сохраняет идентификаторы мероприятия и пользователя из запроса и JWT соответственно. У пользователя может быть до 10 активных броней. Владелец и администратор могут получить или отменить бронь по пути `/bookings/{id}`.

Фоновый обработчик Bookings сохраняет подтверждение брони и публикует `BookingConfirmed` в топик `booking-confirmed`. Для отправки нужен брокер Kafka. По умолчанию Bookings использует `localhost:9092`, другой адрес можно задать через `Kafka__BootstrapServers`. 
