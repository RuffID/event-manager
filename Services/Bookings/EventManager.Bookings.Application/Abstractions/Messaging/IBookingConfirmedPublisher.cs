using EventManager.Contracts;

namespace EventManager.Bookings.Application.Abstractions.Messaging;

/// <summary>Публикует событие о сохранённом подтверждении брони.</summary>
public interface IBookingConfirmedPublisher
{
    /// <summary>Отправляет подтверждение и ожидает результат доставки.</summary>
    Task PublishAsync(BookingConfirmed confirmation, CancellationToken cancellationToken);
}
