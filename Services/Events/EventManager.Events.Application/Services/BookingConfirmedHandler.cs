using EventManager.Contracts;
using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Application.Caching;
using EventManager.Events.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace EventManager.Events.Application.Services;

/// <summary>Учитывает подтверждённые места один раз для каждой брони.</summary>
public class BookingConfirmedHandler(
    IEventRepository events,
    IProcessedConfirmationRepository confirmations,
    IUnitOfWork unitOfWork,
    ICache cache,
    ILogger<BookingConfirmedHandler> logger)
{
    /// <summary>Сохраняет отметку и остаток в одной транзакции, затем удаляет карточку при списании мест.</summary>
    public async Task HandleAsync(BookingConfirmed confirmation, CancellationToken cancellationToken)
    {
        if (await confirmations.ExistsAsync(confirmation.BookingId, cancellationToken))
        {
            return;
        }

        Event? target = await events.GetByIdForUpdateAsync(confirmation.EventId, cancellationToken);
        bool seatsReserved = target is not null && target.TryReserveSeats(confirmation.Quantity);
        if (target is null)
        {
            logger.LogWarning("Skipping booking {BookingId}: event {EventId} was not found.",
                confirmation.BookingId, confirmation.EventId);
        }
        else if (!seatsReserved)
        {
            logger.LogWarning("Skipping booking {BookingId}: event {EventId} has {Available} seats, requested {Quantity}.",
                confirmation.BookingId, confirmation.EventId, target.AvailableSeats, confirmation.Quantity);
        }

        confirmations.Add(confirmation.BookingId);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (seatsReserved)
        {
            await cache.RemoveAsync(EventCacheKeys.Card(confirmation.EventId), cancellationToken);
        }
    }
}
