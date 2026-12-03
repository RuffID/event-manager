using System.Collections.Concurrent;
using EventManager.Bookings.Application.Abstractions.Messaging;
using EventManager.Contracts;

namespace EventManager.Bookings.Application.Tests.Services;

/// <summary>Запоминает подтверждения для проверок без брокера.</summary>
internal sealed class RecordingBookingConfirmedPublisher : IBookingConfirmedPublisher
{
    public ConcurrentQueue<(BookingConfirmed Confirmation, CancellationToken Token)> Published { get; } = new();

    /// <inheritdoc />
    public Task PublishAsync(BookingConfirmed confirmation, CancellationToken cancellationToken)
    {
        Published.Enqueue((confirmation, cancellationToken));

        return Task.CompletedTask;
    }
}
