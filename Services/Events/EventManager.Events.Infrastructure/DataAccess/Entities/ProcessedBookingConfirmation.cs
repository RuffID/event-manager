namespace EventManager.Events.Infrastructure.DataAccess.Entities;

/// <summary>Отметка о том, что Events обработал подтверждение брони.</summary>
internal record ProcessedBookingConfirmation(Guid BookingId);
