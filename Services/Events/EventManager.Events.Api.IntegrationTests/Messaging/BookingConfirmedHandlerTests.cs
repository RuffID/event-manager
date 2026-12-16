using EventManager.Contracts;
using EventManager.Events.Api.IntegrationTests.Infrastructure;
using EventManager.Events.Application.Abstractions.Caching;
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
    /// <summary>Каждая новая бронь списывает места до удаления карточки, повтор ничего не меняет.</summary>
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
        RecordingCache cache = new(database, target.Id);
        await using ServiceProvider services = CreateServices(cache);

        // Act
        await DeliverAsync(services, first, token);
        await DeliverAsync(services, first, token);
        await DeliverAsync(services, second, token);

        // Assert
        Assert.Equal([($"event:{target.Id}", 3), ($"event:{target.Id}", 2)], cache.Removals);
        await using EventsDbContext verify = database.CreateContext();

        Assert.Equal(2, (await verify.Events.SingleAsync(token)).AvailableSeats);
    }

    /// <summary>Пропущенные сообщения не меняют кеш и не мешают списанию по следующей брони.</summary>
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
        RecordingCache cache = new(database, target.Id);
        await using ServiceProvider services = CreateServices(cache);

        // Act
        await DeliverAsync(services, first, token);
        await TestData.SeedAsync(database, [missing]);
        await DeliverAsync(services, first, token);
        await DeliverAsync(services, oversized, token);
        await DeliverAsync(services, last, token);

        // Assert
        Assert.Equal(($"event:{target.Id}", 0), Assert.Single(cache.Removals));
        await using EventsDbContext verify = database.CreateContext();

        Assert.Equal(4, (await verify.Events.SingleAsync(item => item.Id == missing.Id, token)).AvailableSeats);
        Assert.Equal(0, (await verify.Events.SingleAsync(item => item.Id == target.Id, token)).AvailableSeats);
    }

    /// <summary>Подключает обработчик к временной базе теста.</summary>
    private ServiceProvider CreateServices(ICache cache)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(cache);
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

    /// <summary>Запоминает ключ и уже видимый в другом контексте остаток на момент удаления.</summary>
    private class RecordingCache(PostgresFixture database, Guid eventId) : ICache
    {
        public List<(string Key, int AvailableSeats)> Removals { get; } = [];

        /// <summary>Читает сохранённый остаток независимо от контекста обработчика.</summary>
        public async Task RemoveAsync(string key, CancellationToken cancellationToken)
        {
            await using EventsDbContext context = database.CreateContext();

            Event stored = await context.Events.SingleAsync(item => item.Id == eventId, cancellationToken);
            Removals.Add((key, stored.AvailableSeats));
        }

        /// <summary>Обработчик не должен брать остаток из кеша.</summary>
        public Task<(T? Value, bool IsAvailable)> GetAsync<T>(
            string key, CancellationToken cancellationToken) where T : class
        {
            throw new NotSupportedException();
        }

        /// <summary>Обработчик не должен записывать карточку или рейтинг.</summary>
        public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken) where T : class
        {
            throw new NotSupportedException();
        }
    }
}
