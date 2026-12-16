namespace EventManager.Events.Application.Caching;

/// <summary>Сроки хранения публичных данных мероприятий в кеше.</summary>
public class EventCacheOptions
{
    /// <summary>Имя раздела настроек кеша.</summary>
    public const string SECTION_NAME = "EventCache";

    /// <summary>Срок хранения карточки мероприятия.</summary>
    public TimeSpan CardTtl { get; set; }

    /// <summary>Срок хранения рейтинга.</summary>
    public TimeSpan TopTtl { get; set; }
}
