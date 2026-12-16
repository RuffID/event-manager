using EventManager.Events.Application.Abstractions.Caching;

namespace EventManager.Events.Application.Caching;

/// <summary>Координирует заполнение кеша по ключу между запросами одного экземпляра Events.</summary>
internal static class EventCacheLoader
{
    private static readonly Dictionary<string, Entry> Entries = new();

    /// <summary>При промахе повторно проверяет кеш под блокировкой. При сбое Redis читает только источник.</summary>
    public static async Task<T?> GetOrLoadAsync<T>(
        ICache cache,
        string key,
        TimeSpan ttl,
        Func<Task<T?>> load,
        CancellationToken cancellationToken) where T : class
    {
        (T? cached, bool available) = await cache.GetAsync<T>(key, cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        if (!available)
        {
            return await load();
        }

        Entry entry = Register(key);
        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken);
            try
            {
                (cached, available) = await cache.GetAsync<T>(key, cancellationToken);
                if (cached is not null)
                {
                    return cached;
                }

                T? value = await load();
                if (available && value is not null)
                {
                    await cache.SetAsync(key, value, ttl, cancellationToken);
                }

                return value;
            }
            finally
            {
                entry.Semaphore.Release();
            }
        }
        finally
        {
            Unregister(key, entry);
        }
    }

    /// <summary>Учитывает запрос до начала ожидания, чтобы один ключ не получил два семафора.</summary>
    private static Entry Register(string key)
    {
        lock (Entries)
        {
            if (!Entries.TryGetValue(key, out Entry? entry))
            {
                entry = new Entry();
                Entries.Add(key, entry);
            }

            entry.Users++;

            return entry;
        }
    }

    /// <summary>Освобождает семафор после ухода последнего участника, включая отменивших ожидание.</summary>
    private static void Unregister(string key, Entry entry)
    {
        lock (Entries)
        {
            entry.Users--;
            if (entry.Users == 0)
            {
                Entries.Remove(key);
                entry.Semaphore.Dispose();
            }
        }
    }

    /// <summary>Хранит семафор ключа и число запросов, которые им пользуются или ждут его.</summary>
    private class Entry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int Users { get; set; }
    }
}
