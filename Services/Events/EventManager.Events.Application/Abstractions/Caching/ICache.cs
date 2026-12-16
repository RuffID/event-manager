namespace EventManager.Events.Application.Abstractions.Caching;

/// <summary>Хранит временные копии результатов запросов по ключу.</summary>
public interface ICache
{
    /// <summary>Возвращает значение или null, если запись отсутствует, повреждена или кеш недоступен.</summary>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken) where T : class;

    /// <summary>Сохраняет значение на указанный срок, если кеш доступен.</summary>
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken) where T : class;

    /// <summary>Удаляет запись по ключу, если кеш доступен.</summary>
    Task RemoveAsync(string key, CancellationToken cancellationToken);
}
