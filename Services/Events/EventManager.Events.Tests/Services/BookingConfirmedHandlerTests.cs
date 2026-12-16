using EventManager.Contracts;
using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Application.Services;
using EventManager.Events.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EventManager.Events.Application.Tests.Services;

/// <summary>Проверяет обработку подтверждения при сбое хранилища.</summary>
public class BookingConfirmedHandlerTests
{
    /// <summary>Если сохранить списание не удалось, карточка и рейтинг остаются в кеше.</summary>
    [Fact]
    public async Task SaveFailure_PropagatesWithoutChangingCache()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        DateTime now = DateTime.UtcNow;
        DateTime start = now.AddDays(1);
        Event target = Event.Create("Concert", null, start, start.AddHours(1), 5);
        BookingConfirmed confirmation = new(Guid.NewGuid(), target.Id, Guid.NewGuid(), 2, now);
        RecordingEventRepository events = new() { Event = target };
        InvalidOperationException failure = new("Storage unavailable.");
        RecordingUnitOfWork work = new() { SaveError = failure };
        Mock<ICache> cache = new();
        BookingConfirmedHandler handler = new(events, Mock.Of<IProcessedConfirmationRepository>(),
            work, cache.Object, NullLogger<BookingConfirmedHandler>.Instance);

        // Act
        Task processing = handler.HandleAsync(confirmation, token);

        // Assert
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => processing));
        Assert.Equal(3, target.AvailableSeats);
        Assert.Equal(token, Assert.Single(work.SavedTokens));
        cache.VerifyNoOtherCalls();
    }
}
