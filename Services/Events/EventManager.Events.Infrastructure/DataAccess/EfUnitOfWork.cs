using EventManager.Events.Application.Abstractions.Persistence;

namespace EventManager.Events.Infrastructure.DataAccess
{
    /// <summary>Сохраняет изменения общего scoped-контекста, которым владеет DI.</summary>
    /// <param name="context">Контекст текущей единицы работы.</param>
    public class EfUnitOfWork(EventsDbContext context) : IUnitOfWork
    {
        /// <inheritdoc />
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            return context.SaveChangesAsync(cancellationToken);
        }
    }
}
