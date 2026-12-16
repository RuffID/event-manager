using System.Text.Json;
using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Caching;
using EventManager.Events.Application.Models.Dtos;
using EventManager.Events.Infrastructure.Caching;
using EventManager.Events.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace EventManager.Events.Api.Tests.Caching;

/// <summary>Проверяет работу кеша без подключения к Redis.</summary>
public class RedisCacheTests
{
    private const string KEY = "events:top10";
    private readonly Mock<IDatabase> _database = new(MockBehavior.Strict);
    private readonly Mock<ILogger<RedisCache>> _logger = new();
    private readonly ICache _cache;

    /// <summary>Подменяет команды Redis для каждого теста.</summary>
    public RedisCacheTests()
    {
        Mock<IConnectionMultiplexer> connection = new();
        connection.Setup(client => client.GetDatabase()).Returns(_database.Object);

        _cache = new RedisCache(connection.Object, _logger.Object);
    }

    /// <summary>Кеш из DI отправляет команды через зарегистрированное соединение.</summary>
    [Fact]
    public async Task AddInfrastructure_UsesRegisteredConnectionForCache()
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:EventsConnection"] = "Host=test",
            ["Redis:ConnectionString"] = "test",
            ["EventCache:CardTtl"] = "00:00:17",
            ["EventCache:TopTtl"] = "00:00:43",
            ["Kafka:BootstrapServers"] = "test",
            ["Kafka:ConsumerGroup"] = "test"
        }).Build();
        Mock<IConnectionMultiplexer> connection = new();
        connection.Setup(client => client.GetDatabase()).Returns(_database.Object);
        _database.Setup(db => db.KeyDeleteAsync(KEY)).ReturnsAsync(false);

        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddSingleton(connection.Object);
        using ServiceProvider provider = services.BuildServiceProvider();

        // Act
        ICache cache = provider.GetRequiredService<ICache>();
        EventCacheOptions settings = provider.GetRequiredService<EventCacheOptions>();
        await cache.RemoveAsync(KEY, CancellationToken.None);

        // Assert
        Assert.Same(cache, provider.GetRequiredService<ICache>());
        Assert.Equal(TimeSpan.FromSeconds(17), settings.CardTtl);
        Assert.Equal(TimeSpan.FromSeconds(43), settings.TopTtl);
        _database.Verify(db => db.KeyDeleteAsync(KEY), Times.Once);
    }

    /// <summary>Карточка сохраняется вместе с TTL и читается по тому же ключу.</summary>
    [Fact]
    public async Task SetAndGet_PreserveEventAndUseSpecifiedTtl()
    {
        // Arrange
        EventDto card = new() { Id = Guid.NewGuid(), Title = "Концерт", TotalSeats = 12, AvailableSeats = 8 };
        string key = $"event:{card.Id}";
        string json = JsonSerializer.Serialize(card);
        TimeSpan ttl = TimeSpan.FromSeconds(30);
        _database.Setup(db => db.StringSetAsync(key, json, ttl)).ReturnsAsync(true);
        _database.Setup(db => db.StringGetAsync(key)).ReturnsAsync((RedisValue)json);

        // Act
        await _cache.SetAsync(key, card, ttl, CancellationToken.None);
        (EventDto? result, bool isAvailable) = await _cache.GetAsync<EventDto>(key, CancellationToken.None);

        // Assert
        _database.Verify(db => db.StringSetAsync(key, json, ttl), Times.Once);
        Assert.True(isAvailable);
        Assert.NotNull(result);
        Assert.Equal(card.Id, result.Id);
        Assert.Equal(card.Title, result.Title);
        Assert.Equal(card.AvailableSeats, result.AvailableSeats);
    }

    /// <summary>Пустой рейтинг остаётся попаданием в кеш.</summary>
    [Fact]
    public async Task Get_ReturnsEmptyList_WhenRankingIsEmpty()
    {
        // Arrange
        _database.Setup(db => db.StringGetAsync(KEY)).ReturnsAsync((RedisValue)"[]");

        // Act
        (List<EventDto>? result, bool isAvailable) = await _cache.GetAsync<List<EventDto>>(KEY, CancellationToken.None);

        // Assert
        Assert.True(isAvailable);
        Assert.NotNull(result);
        Assert.Empty(result);
    }

    /// <summary>Обычный промах не вызывает предупреждений.</summary>
    [Fact]
    public async Task Get_ReturnsNull_WhenKeyIsMissing()
    {
        // Arrange
        _database.Setup(db => db.StringGetAsync(KEY)).ReturnsAsync(RedisValue.Null);

        // Act
        (EventDto[]? result, bool isAvailable) = await _cache.GetAsync<EventDto[]>(KEY, CancellationToken.None);

        // Assert
        Assert.True(isAvailable);
        Assert.Null(result);
        _database.Verify(db => db.StringGetAsync(KEY), Times.Once);
        _logger.VerifyNoOtherCalls();
    }

    /// <summary>Повреждённая копия даёт промах с предупреждением.</summary>
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    public async Task Get_LogsWarning_WhenJsonIsInvalid(string json)
    {
        // Arrange
        _database.Setup(db => db.StringGetAsync(KEY)).ReturnsAsync((RedisValue)json);

        // Act
        (EventDto[]? result, bool isAvailable) = await _cache.GetAsync<EventDto[]>(KEY, CancellationToken.None);

        // Assert
        Assert.True(isAvailable);
        Assert.Null(result);
        Assert.Equal(LogLevel.Warning, Assert.Single(_logger.Invocations).Arguments[0]);
    }

    /// <summary>Кеш прекращает ожидание, даже если клиент Redis не завершает команды.</summary>
    [Fact]
    public async Task Cache_StopsWaiting_WhenRedisCommandsDoNotComplete()
    {
        // Arrange
        CancellationToken token = TestContext.Current.CancellationToken;
        TimeSpan ttl = TimeSpan.FromMinutes(1);
        TaskCompletionSource<RedisValue> read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> write = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _database.Setup(db => db.StringGetAsync(KEY)).Returns(read.Task);
        _database.Setup(db => db.StringSetAsync(KEY, "[]", ttl)).Returns(write.Task);
        _database.Setup(db => db.KeyDeleteAsync(KEY)).Returns(write.Task);

        // Act
        var pendingRead = _cache.GetAsync<EventDto[]>(KEY, token);
        Task save = _cache.SetAsync(KEY, Array.Empty<EventDto>(), ttl, token);
        Task remove = _cache.RemoveAsync(KEY, token);
        await Task.WhenAll(pendingRead, save, remove).WaitAsync(TimeSpan.FromSeconds(3), token);
        (EventDto[]? result, bool isAvailable) = await pendingRead;

        // Assert
        Assert.False(isAvailable);
        Assert.Null(result);
        Assert.Equal(3, _logger.Invocations.Count);
        Assert.All(_logger.Invocations, call => Assert.Equal(LogLevel.Warning, call.Arguments[0]));
    }

    /// <summary>При разрыве связи или тайм-ауте все три операции завершаются с предупреждением.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cache_LogsFailuresWithoutThrowing_WhenRedisIsUnavailable(bool timeout)
    {
        // Arrange
        Exception error;
        if (timeout)
        {
            error = new RedisTimeoutException(CommandFlags.None, "Timeout", CommandStatus.Sent);
        }
        else
        {
            error = new RedisConnectionException(ConnectionFailureType.UnableToConnect, CommandFlags.None, "Offline");
        }

        TimeSpan ttl = TimeSpan.FromMinutes(1);
        _database.Setup(db => db.StringGetAsync(KEY)).ThrowsAsync(error);
        _database.Setup(db => db.StringSetAsync(KEY, "[]", ttl)).ThrowsAsync(error);
        _database.Setup(db => db.KeyDeleteAsync(KEY)).ThrowsAsync(error);

        // Act
        (EventDto[]? result, bool isAvailable) = await _cache.GetAsync<EventDto[]>(KEY, CancellationToken.None);
        await _cache.SetAsync(KEY, Array.Empty<EventDto>(), ttl, CancellationToken.None);
        await _cache.RemoveAsync(KEY, CancellationToken.None);

        // Assert
        Assert.False(isAvailable);
        Assert.Null(result);
        _database.Verify(db => db.KeyDeleteAsync(KEY), Times.Once);
        Assert.Equal(3, _logger.Invocations.Count);
        Assert.All(_logger.Invocations, call => Assert.Equal(LogLevel.Warning, call.Arguments[0]));
    }

    /// <summary>При неверном TTL запись не отправляется.</summary>
    [Fact]
    public async Task Set_RejectsZeroTtl()
    {
        // Arrange
        EventDto[] events = [];

        // Act
        Func<Task> action = () => _cache.SetAsync(KEY, events, TimeSpan.Zero, CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(action);
        _database.VerifyNoOtherCalls();
    }

    /// <summary>Отменённый запрос не отправляет команды Redis.</summary>
    [Fact]
    public async Task Cache_SkipsCommands_WhenAlreadyCancelled()
    {
        // Arrange
        CancellationToken token = new(canceled: true);

        // Act
        Task read = _cache.GetAsync<EventDto[]>(KEY, token);
        Task write = _cache.SetAsync(KEY, Array.Empty<EventDto>(), TimeSpan.FromMinutes(1), token);
        Task remove = _cache.RemoveAsync(KEY, token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => remove);
        _database.VerifyNoOtherCalls();
    }

    /// <summary>Отмена прерывает ожидание ответа уже отправленной команды.</summary>
    [Fact]
    public async Task Get_StopsWaiting_WhenCancelledDuringRead()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();

        TaskCompletionSource<RedisValue> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _database.Setup(db => db.StringGetAsync(KEY)).Returns(response.Task);

        // Act
        Task read = _cache.GetAsync<EventDto[]>(KEY, cancellation.Token);
        cancellation.Cancel();
        response.SetResult(RedisValue.Null);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
        _logger.VerifyNoOtherCalls();
    }

    /// <summary>Ошибка прав доступа не считается временной потерей связи.</summary>
    [Fact]
    public async Task Get_PropagatesServerError()
    {
        // Arrange
        RedisServerException error = new(RedisErrorKind.NoPermission, CommandFlags.None, "NOPERM");
        _database.Setup(db => db.StringGetAsync(KEY)).ThrowsAsync(error);

        // Act
        Func<Task> action = () => _cache.GetAsync<EventDto[]>(KEY, CancellationToken.None);

        // Assert
        await Assert.ThrowsAsync<RedisServerException>(action);
    }
}
