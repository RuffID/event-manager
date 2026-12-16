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

/// <summary>Проверяет чтение карточек и рейтинга через кеш и порядок удаления карточки.</summary>
public class EventServiceCacheTests
{
    private const string TOP_KEY = "events:top10";
    private readonly Mock<ICache> _cache = new(MockBehavior.Strict);
    private readonly RecordingEventRepository _events = new();
    private readonly EventCacheOptions _options = new()
    {
        CardTtl = TimeSpan.FromSeconds(13),
        TopTtl = TimeSpan.FromSeconds(47)
    };
    private readonly EventService _service;

    /// <summary>Создаёт сервис без подключения к Redis и PostgreSQL.</summary>
    public EventServiceCacheTests()
    {
        _service = new EventService(_events, new RecordingUnitOfWork(), _cache.Object, _options);
    }

    /// <summary>Пока сохранение не завершилось, сервис не удаляет карточку.</summary>
    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task Write_WaitsForSaveBeforeInvalidatingCard(string operation)
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        DateTime start = DateTime.UtcNow.AddDays(1);
        Event target = Event.Create("Concert", null, start, start.AddHours(1), 10);
        _events.Event = target;
        TaskCompletionSource<int> save = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IUnitOfWork> work = new();
        work.Setup(unit => unit.SaveChangesAsync(token)).Returns(save.Task);
        _cache.Setup(cache => cache.RemoveAsync(It.IsAny<string>(), token)).Returns(Task.CompletedTask);
        EventService service = new(_events, work.Object, _cache.Object, _options);

        // Act
        Task<bool> write = WriteEventAsync(service, operation, target, token);

        // Assert
        work.Verify(unit => unit.SaveChangesAsync(token), Times.Once);
        _cache.VerifyNoOtherCalls();

        // Act
        save.SetResult(1);
        bool success = await write;

        // Assert
        Assert.True(success);
        Guid id = target.Id;
        if (operation == "create")
        {
            id = Assert.IsType<Event>(_events.Added).Id;
        }

        _cache.Verify(cache => cache.RemoveAsync($"event:{id}", token), Times.Once);
        _cache.VerifyNoOtherCalls();
    }

    /// <summary>Готовая карточка возвращается без чтения репозитория и продления TTL.</summary>
    [Fact]
    public async Task CardHit_SkipsRepository()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        EventDto card = new EventDto { Id = Guid.NewGuid(), Title = "Concert" };
        _cache.Setup(cache => cache.GetAsync<EventDto>($"event:{card.Id}", token)).ReturnsAsync((card, true));

        // Act
        ServiceResult<EventDto> result = await _service.GetEventByIdAsync(card.Id, token);

        // Assert
        Assert.True(result.Success);
        Assert.Same(card, result.Data);
        Assert.Empty(_events.Calls);
    }

    /// <summary>Попадание в кеш исключает расчёт рейтинга даже для пустого списка.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TopHit_SkipsRepository(bool empty)
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        List<EventDto> ranking = [];
        if (!empty)
        {
            ranking.Add(new EventDto { Id = Guid.NewGuid() });
        }

        _cache.Setup(cache => cache.GetAsync<List<EventDto>>(TOP_KEY, token)).ReturnsAsync((ranking, true));

        // Act
        IReadOnlyList<EventDto> result = await _service.GetTopEventsAsync(token);

        // Assert
        Assert.Same(ranking, result);
        Assert.Empty(_events.Calls);
    }

    /// <summary>При промахе сервис сохраняет весь результат с заданным сроком и в порядке репозитория.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TopMiss_CachesEntireRanking(bool empty)
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        if (!empty)
        {
            DateTime start = DateTime.UtcNow.AddDays(1);
            Event first = Event.Create("First", null, start, start.AddHours(1), 10);
            Event second = Event.Create("Second", null, start, start.AddHours(1), 20);
            Assert.True(first.TryReserveSeats(7));
            _events.TopEvents = [first, second];
        }

        _cache.Setup(cache => cache.GetAsync<List<EventDto>>(TOP_KEY, token)).ReturnsAsync((null, true));
        _cache.Setup(cache => cache.SetAsync(TOP_KEY, It.IsAny<List<EventDto>>(), _options.TopTtl, token))
            .Returns(Task.CompletedTask);

        // Act
        IReadOnlyList<EventDto> result = await _service.GetTopEventsAsync(token);

        // Assert
        Assert.Equal(("top", Guid.Empty, token), Assert.Single(_events.Calls));
        Assert.Equal(_events.TopEvents.Select(item => (item.Id, item.AvailableSeats)),
            result.Select(item => (item.Id, item.AvailableSeats)));
        _cache.Verify(cache => cache.GetAsync<List<EventDto>>(TOP_KEY, token), Times.Exactly(2));
        _cache.Verify(cache => cache.SetAsync(TOP_KEY, It.Is<List<EventDto>>(list => list == result),
            _options.TopTtl, token), Times.Once);
        _cache.VerifyNoOtherCalls();
    }

    /// <summary>Если Redis стал недоступен при повторном чтении, сервис не пытается записать карточку.</summary>
    [Fact]
    public async Task CardMiss_CacheFailsDuringRecheck_ReadsRepositoryWithoutWriting()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        DateTime start = DateTime.UtcNow.AddDays(1);
        Event existing = Event.Create("Concert", null, start, start.AddHours(1), 10);
        _events.Event = existing;
        string key = $"event:{existing.Id}";
        _cache.SetupSequence(cache => cache.GetAsync<EventDto>(key, token))
            .ReturnsAsync((null, true))
            .ReturnsAsync((null, false));

        // Act
        ServiceResult<EventDto> result = await _service.GetEventByIdAsync(existing.Id, token);

        // Assert
        Assert.Equal(existing.Id, Assert.IsType<EventDto>(result.Data).Id);
        Assert.Equal(("read", existing.Id, token), Assert.Single(_events.Calls));
        _cache.Verify(cache => cache.GetAsync<EventDto>(key, token), Times.Exactly(2));
        _cache.VerifyNoOtherCalls();
    }

    /// <summary>После ошибки чтения сервис возвращает карточку и рейтинг из БД без записи в кеш.</summary>
    [Fact]
    public async Task CacheUnavailable_ReturnsCardAndRankingWithoutWriting()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        DateTime start = DateTime.UtcNow.AddDays(1);
        Event existing = Event.Create("Concert", null, start, start.AddHours(1), 10);
        _events.Event = existing;
        _events.TopEvents = [existing];
        string key = $"event:{existing.Id}";
        _cache.Setup(cache => cache.GetAsync<EventDto>(key, token)).ReturnsAsync((null, false));
        _cache.Setup(cache => cache.GetAsync<List<EventDto>>(TOP_KEY, token)).ReturnsAsync((null, false));

        // Act
        ServiceResult<EventDto> card = await _service.GetEventByIdAsync(existing.Id, token);
        IReadOnlyList<EventDto> ranking = await _service.GetTopEventsAsync(token);

        // Assert
        Assert.True(card.Success);
        Assert.Equal(existing.Id, Assert.IsType<EventDto>(card.Data).Id);
        Assert.Equal(existing.Id, Assert.Single(ranking).Id);
        _cache.Verify(cache => cache.GetAsync<EventDto>(key, token), Times.Once);
        _cache.Verify(cache => cache.GetAsync<List<EventDto>>(TOP_KEY, token), Times.Once);
        _cache.VerifyNoOtherCalls();
    }

    /// <summary>Выполняет выбранную операцию записи и возвращает признак успеха.</summary>
    private static async Task<bool> WriteEventAsync(
        EventService service, string operation, Event target, CancellationToken token)
    {
        if (operation == "create")
        {
            CreateEventDto input = new()
            {
                Title = target.Title,
                StartAt = target.StartAt,
                EndAt = target.EndAt,
                TotalSeats = target.TotalSeats
            };

            return (await service.CreateEventAsync(input, token)).Success;
        }

        if (operation == "update")
        {
            UpdateEventDto input = new()
            {
                Title = "Updated",
                StartAt = target.StartAt,
                EndAt = target.EndAt
            };

            return (await service.UpdateEventAsync(target.Id, input, token)).Success;
        }

        if (operation == "delete")
        {
            return (await service.DeleteEventAsync(target.Id, token)).Success;
        }

        throw new ArgumentOutOfRangeException(nameof(operation));
    }
}
