using EventManager.Contracts;
using EventManager.Events.Api.IntegrationTests.Infrastructure;
using EventManager.Events.Application.Extensions;
using EventManager.Events.Application.Services;
using EventManager.Events.Domain.Entities;
using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventManager.Events.Api.IntegrationTests.Messaging;

/// <summary>Проверяет результат обработки подтверждений через отдельные контексты PostgreSQL.</summary>
[Collection(PostgreSqlCollection.NAME)]
public class BookingConfirmedHandlerTests(PostgresFixture database)
{
    /// <summary>Повтор одной брони игнорируется, другая бронь того же мероприятия списывает свои места.</summary>
    [Fact]
    public async Task RedeliveryInNewScope_DecrementsSeatsOnlyOncePerBooking()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        await database.ResetAsync();
        Event target = TestData.CreateEvent(seats: 5);
        await TestData.SeedAsync(database, [target]);
        BookingConfirmed first = new(Guid.NewGuid(), target.Id, Guid.NewGuid(), 2, DateTime.UtcNow);
        BookingConfirmed second = first with { BookingId = Guid.NewGuid(), Quantity = 1 };
        await using ServiceProvider services = CreateServices();

        // Act
        await DeliverAsync(services, first, token);
        await DeliverAsync(services, first, token);
        await DeliverAsync(services, second, token);

        // Assert
        await using EventsDbContext verify = database.CreateContext();
        Assert.Equal(2, (await verify.Events.SingleAsync(token)).AvailableSeats);
    }

    /// <summary>Пропуск отсутствующего мероприятия и нехватки мест позволяет обработать следующую бронь.</summary>
    [Fact]
    public async Task MissingEventAndInsufficientSeats_LeaveSeatsForNextBooking()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        await database.ResetAsync();
        Event target = TestData.CreateEvent(seats: 3);
        Event missing = TestData.CreateEvent(seats: 4);
        await TestData.SeedAsync(database, [target]);
        BookingConfirmed first = new(Guid.NewGuid(), missing.Id, Guid.NewGuid(), 1, DateTime.UtcNow);
        BookingConfirmed oversized = first with { BookingId = Guid.NewGuid(), EventId = target.Id, Quantity = 4 };
        BookingConfirmed last = oversized with { BookingId = Guid.NewGuid(), Quantity = 3 };
        await using ServiceProvider services = CreateServices();

        // Act
        await DeliverAsync(services, first, token);
        await TestData.SeedAsync(database, [missing]);
        await DeliverAsync(services, first, token);
        await DeliverAsync(services, oversized, token);
        await DeliverAsync(services, last, token);

        // Assert
        await using EventsDbContext verify = database.CreateContext();
        Assert.Equal(4, (await verify.Events.SingleAsync(item => item.Id == missing.Id, token)).AvailableSeats);
        Assert.Equal(0, (await verify.Events.SingleAsync(item => item.Id == target.Id, token)).AvailableSeats);
    }

    /// <summary>Подключает обработчик к временной базе теста.</summary>
    private ServiceProvider CreateServices()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddScoped(_ => database.CreateContext());
        services.AddRepositories();
        services.AddApplication();
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Обрабатывает одну доставку в новом scope, как подписчик Kafka.</summary>
    private static async Task DeliverAsync(ServiceProvider services, BookingConfirmed confirmation, CancellationToken token)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        BookingConfirmedHandler handler = scope.ServiceProvider.GetRequiredService<BookingConfirmedHandler>();
        await handler.HandleAsync(confirmation, token);
    }
}
