using EventManager.Contracts;
using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace EventManager.Events.Application.Services;

/// <summary>Учитывает подтверждённые места один раз для каждой брони.</summary>
public class BookingConfirmedHandler(
    IEventRepository events,
    IProcessedConfirmationRepository confirmations,
    IUnitOfWork unitOfWork,
    ILogger<BookingConfirmedHandler> logger)
{
    /// <summary>Сохраняет отметку о подтверждении и изменение остатка в одной транзакции.</summary>
    public async Task HandleAsync(BookingConfirmed confirmation, CancellationToken cancellationToken)
    {
        if (await confirmations.ExistsAsync(confirmation.BookingId, cancellationToken))
        {
            return;
        }

        Event? target = await events.GetByIdForUpdateAsync(confirmation.EventId, cancellationToken);
        if (target is null)
        {
            logger.LogWarning("Skipping booking {BookingId}: event {EventId} was not found.",
                confirmation.BookingId, confirmation.EventId);
        }
        else if (!target.TryReserveSeats(confirmation.Quantity))
        {
            logger.LogWarning("Skipping booking {BookingId}: event {EventId} has {Available} seats, requested {Quantity}.",
                confirmation.BookingId, confirmation.EventId, target.AvailableSeats, confirmation.Quantity);
        }

        confirmations.Add(confirmation.BookingId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
