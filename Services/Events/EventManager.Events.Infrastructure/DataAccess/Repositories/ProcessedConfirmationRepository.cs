using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Infrastructure.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace EventManager.Events.Infrastructure.DataAccess.Repositories;

/// <summary>Работает с отметками подтверждений в общем контексте текущего сообщения.</summary>
internal class ProcessedConfirmationRepository(EventsDbContext context) : IProcessedConfirmationRepository
{
    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        return context.Set<ProcessedBookingConfirmation>().AnyAsync(item => item.BookingId == bookingId, cancellationToken);
    }

    /// <inheritdoc />
    public void Add(Guid bookingId)
    {
        context.Add(new ProcessedBookingConfirmation(bookingId));
    }
}
