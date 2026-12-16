using System.Text.Json;
using EventManager.Events.Application.Abstractions.Caching;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace EventManager.Events.Infrastructure.Caching;

/// <summary>Хранит результаты запросов в Redis в формате JSON.</summary>
public sealed class RedisCache(IConnectionMultiplexer connection, ILogger<RedisCache> logger) : ICache
{
    // Клиент Redis может сообщить о тайм-ауте позже, поэтому ограничиваем и ожидание запроса.
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMilliseconds(200);
    private readonly IDatabase _database = connection.GetDatabase();

    /// <inheritdoc />
    public async Task<(T? Value, bool IsAvailable)> GetAsync<T>(
        string key, CancellationToken cancellationToken) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();

        RedisValue raw;
        try
        {
            raw = await _database.StringGetAsync(key).WaitAsync(CommandTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is RedisConnectionException or TimeoutException)
        {
            logger.LogWarning("Redis read failed for {Key}: {ErrorType}", key, ex.GetType().Name);

            return (null, false);
        }

        if (raw.IsNull)
        {
            return (null, true);
        }

        try
        {
            T value = JsonSerializer.Deserialize<T>(raw.ToString()) ?? throw new JsonException();

            return (value, true);
        }
        catch (JsonException)
        {
            logger.LogWarning("Invalid cached JSON for {Key}", key);

            return (null, true);
        }
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(value);
        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl));
        }

        string json = JsonSerializer.Serialize(value);

        try
        {
            await _database.StringSetAsync(key, json, ttl).WaitAsync(CommandTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is RedisConnectionException or TimeoutException)
        {
            logger.LogWarning("Redis write failed for {Key}: {ErrorType}", key, ex.GetType().Name);
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await _database.KeyDeleteAsync(key).WaitAsync(CommandTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is RedisConnectionException or TimeoutException)
        {
            logger.LogWarning("Redis delete failed for {Key}: {ErrorType}", key, ex.GetType().Name);
        }
    }
}
