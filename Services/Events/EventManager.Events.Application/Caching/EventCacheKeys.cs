namespace EventManager.Events.Application.Caching;

/// <summary>Ключи публичных данных мероприятий.</summary>
internal static class EventCacheKeys
{
    /// <summary>Общий рейтинг по доле проданных мест.</summary>
    public const string TOP_TEN = "events:top10";

    /// <summary>Возвращает ключ карточки мероприятия.</summary>
    public static string Card(Guid id)
    {
        return $"event:{id}";
    }
}
