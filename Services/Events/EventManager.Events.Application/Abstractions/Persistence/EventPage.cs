using EventManager.Events.Domain.Entities;

namespace EventManager.Events.Application.Abstractions.Persistence
{
    /// <summary>Содержит материализованную страницу событий и количество записей до пагинации.</summary>
    /// <param name="Items">Сущности текущей страницы без отслеживания.</param>
    /// <param name="TotalCount">Общее количество отфильтрованных событий.</param>
    public record EventPage(IReadOnlyList<Event> Items, int TotalCount);
}
