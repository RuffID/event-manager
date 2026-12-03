using EventManager.Bookings.Application.Abstractions.Persistence;

namespace EventManager.Bookings.Infrastructure.DataAccess
{
    /// <summary>Сохраняет изменения общего scoped-контекста, которым владеет DI.</summary>
    /// <param name="context">Контекст текущей единицы работы.</param>
    public class EfUnitOfWork(BookingsDbContext context) : IUnitOfWork
    {
        /// <inheritdoc />
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            return context.SaveChangesAsync(cancellationToken);
        }
    }
}
