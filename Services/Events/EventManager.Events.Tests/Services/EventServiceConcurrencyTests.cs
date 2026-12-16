using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Application.Caching;
using EventManager.Events.Application.Models.Dtos;
using EventManager.Events.Application.Models.Results;
using EventManager.Events.Application.Services;
using EventManager.Events.Domain.Entities;
using Moq;
using Xunit;

namespace EventManager.Events.Application.Tests.Services;

/// <summary>Проверяет одновременное чтение через разные экземпляры сервиса в одном процессе.</summary>
public class EventServiceConcurrencyTests
{
    private readonly Mock<ICache> _cache = new(MockBehavior.Strict);
    private readonly Mock<IEventRepository> _events = new(MockBehavior.Strict);
    private readonly EventCacheOptions _options = new()
    {
        CardTtl = TimeSpan.FromSeconds(30),
        TopTtl = TimeSpan.FromSeconds(60)
    };

    /// <summary>Запросы одной карточки делят загрузку, а другую карточку можно прочитать сразу.</summary>
    [Fact]
    public async Task CardMiss_LoadsOnceWithoutBlockingOtherCards()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        Event first = CreateEvent();
        Event other = CreateEvent();
        SetupCache<EventDto>($"event:{first.Id}", _options.CardTtl);
        SetupCache<EventDto>($"event:{other.Id}", _options.CardTtl);
        TaskCompletionSource<Event?> read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _events.Setup(repo => repo.GetByIdAsync(first.Id, token)).Returns(read.Task);
        _events.Setup(repo => repo.GetByIdAsync(other.Id, token)).ReturnsAsync(other);

        // Act
        Task<ServiceResult<EventDto>> owner = CreateService().GetEventByIdAsync(first.Id, token);
        Task<ServiceResult<EventDto>> waiting = CreateService().GetEventByIdAsync(first.Id, token);
        Task<ServiceResult<EventDto>> independent = CreateService().GetEventByIdAsync(other.Id, token);
        bool otherCompleted = independent.IsCompletedSuccessfully;
        read.SetResult(first);
        ServiceResult<EventDto>[] results = await Task.WhenAll(owner, waiting, independent);

        // Assert
        Assert.True(otherCompleted);
        Assert.Equal(first.Id, Assert.IsType<EventDto>(results[0].Data).Id);
        Assert.Equal(first.Id, Assert.IsType<EventDto>(results[1].Data).Id);
        Assert.Equal(other.Id, Assert.IsType<EventDto>(results[2].Data).Id);
        _events.Verify(repo => repo.GetByIdAsync(first.Id, token), Times.Once);
        _events.Verify(repo => repo.GetByIdAsync(other.Id, token), Times.Once);
    }

    /// <summary>При одновременных промахах даже пустой рейтинг вычисляется один раз.</summary>
    [Fact]
    public async Task TopMiss_LoadsOnceAcrossRequests()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        SetupCache<List<EventDto>>("events:top10", _options.TopTtl);
        TaskCompletionSource<IReadOnlyList<Event>> read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _events.Setup(repo => repo.GetTopEventsAsync(token)).Returns(read.Task);

        // Act
        Task<IReadOnlyList<EventDto>> owner = CreateService().GetTopEventsAsync(token);
        Task<IReadOnlyList<EventDto>> waiting = CreateService().GetTopEventsAsync(token);
        read.SetResult([]);
        IReadOnlyList<EventDto>[] results = await Task.WhenAll(owner, waiting);

        // Assert
        Assert.All(results, Assert.Empty);
        _events.Verify(repo => repo.GetTopEventsAsync(token), Times.Once);
    }

    /// <summary>Отмена ожидающего запроса не мешает загрузке и остальным читателям.</summary>
    [Fact]
    public async Task CancelledWaiter_LeavesOtherReadersRunning()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        Event target = CreateEvent();
        SetupCache<EventDto>($"event:{target.Id}", _options.CardTtl);
        TaskCompletionSource<Event?> read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _events.Setup(repo => repo.GetByIdAsync(target.Id, token)).Returns(read.Task);

        // Act
        Task<ServiceResult<EventDto>> owner = CreateService().GetEventByIdAsync(target.Id, token);
        Task<ServiceResult<EventDto>> cancelled = CreateService().GetEventByIdAsync(target.Id, cancellation.Token);
        cancellation.Cancel();
        Task<ServiceResult<EventDto>> waiting = CreateService().GetEventByIdAsync(target.Id, token);
        read.SetResult(target);
        ServiceResult<EventDto>[] results = await Task.WhenAll(owner, waiting);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.All(results, result => Assert.True(result.Success));
        _events.Verify(repo => repo.GetByIdAsync(target.Id, token), Times.Once);
    }

    /// <summary>После ошибки первого чтения следующий запрос может заполнить кеш.</summary>
    [Fact]
    public async Task FailedLoad_AllowsWaitingRequestToRetry()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        Event target = CreateEvent();
        SetupCache<EventDto>($"event:{target.Id}", _options.CardTtl);
        TaskCompletionSource<Event?> read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _events.SetupSequence(repo => repo.GetByIdAsync(target.Id, token))
            .Returns(read.Task)
            .ReturnsAsync(target);

        // Act
        Task<ServiceResult<EventDto>> owner = CreateService().GetEventByIdAsync(target.Id, token);
        Task<ServiceResult<EventDto>> waiting = CreateService().GetEventByIdAsync(target.Id, token);
        bool wasWaiting = !waiting.IsCompleted;
        read.SetException(new InvalidOperationException());

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => owner);
        Assert.True(wasWaiting);
        Assert.True((await waiting).Success);
    }

    /// <summary>Имитирует промах до первой записи и попадание после неё.</summary>
    private void SetupCache<T>(string key, TimeSpan ttl) where T : class
    {
        T? value = null;
        _cache.Setup(cache => cache.GetAsync<T>(key, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => (value, true));
        _cache.Setup(cache => cache.SetAsync(key, It.IsAny<T>(), ttl, It.IsAny<CancellationToken>()))
            .Callback<string, T, TimeSpan, CancellationToken>((_, item, _, _) => value = item)
            .Returns(Task.CompletedTask);
    }

    /// <summary>Создаёт новый сервис с общим кешем и наблюдаемым репозиторием.</summary>
    private EventService CreateService()
    {
        return new EventService(_events.Object, new RecordingUnitOfWork(), _cache.Object, _options);
    }

    /// <summary>Создаёт мероприятие с уникальным идентификатором.</summary>
    private static Event CreateEvent()
    {
        DateTime start = DateTime.UtcNow.AddDays(1);

        return Event.Create("Concert", null, start, start.AddHours(1), 10);
    }
}
