using EventManager.Contracts;
using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Application.Services;
using EventManager.Events.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EventManager.Events.Application.Tests.Services;

/// <summary>Проверяет, как сохранение подтверждения брони влияет на кеш.</summary>
public class BookingConfirmedHandlerTests
{
    /// <summary>После сохранения списания обработчик удаляет только карточку мероприятия.</summary>
    [Fact]
    public async Task Handle_WaitsForSeatChangeToBeSavedBeforeRemovingOnlyTheCard()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        DateTime now = DateTime.UtcNow;
        DateTime start = now.AddDays(1);
        Event target = Event.Create("Concert", null, start, start.AddHours(1), 5);
        BookingConfirmed confirmation = new(Guid.NewGuid(), target.Id, Guid.NewGuid(), 2, now);
        RecordingEventRepository events = new() { Event = target };
        Mock<IProcessedConfirmationRepository> confirmations = new();
        confirmations.Setup(repository => repository.ExistsAsync(confirmation.BookingId, token)).ReturnsAsync(false);
        TaskCompletionSource<int> save = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IUnitOfWork> work = new();
        work.Setup(unit => unit.SaveChangesAsync(token)).Returns(save.Task);
        Mock<ICache> cache = new();
        BookingConfirmedHandler handler = new(events, confirmations.Object, work.Object, cache.Object,
            NullLogger<BookingConfirmedHandler>.Instance);

        // Act
        Task processing = handler.HandleAsync(confirmation, token);

        // Assert
        Assert.Equal(("update", target.Id, token), Assert.Single(events.Calls));
        Assert.Equal(3, target.AvailableSeats);
        confirmations.Verify(repository => repository.Add(confirmation.BookingId), Times.Once);
        work.Verify(unit => unit.SaveChangesAsync(token), Times.Once);
        cache.VerifyNoOtherCalls();

        // Act
        save.SetResult(2);
        await processing;

        // Assert
        cache.Verify(item => item.RemoveAsync($"event:{target.Id}", token), Times.Once);
        cache.VerifyNoOtherCalls();
    }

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
