using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Bookings.Application.Models.Dtos;

namespace EventManager.Bookings.Application.Mappers
{
    /// <summary>
    /// Содержит методы преобразования сущностей бронирований и DTO.
    /// </summary>
    internal static class BookingMapper
    {
        /// <summary>Преобразует сущность брони в DTO для ответа API.</summary>
        /// <param name="booking">Сущность брони.</param>
        /// <returns>DTO с данными брони.</returns>
        public static BookingInfo ToInfo(this Booking booking)
        {
            (BookingStatus status, DateTime? processedAt) = booking.GetProcessingState();

            return new BookingInfo
            {
                Id = booking.Id,
                EventId = booking.EventId,
                UserId = booking.UserId,
                Status = status,
                CreatedAt = booking.CreatedAt,
                ProcessedAt = processedAt
            };
        }
    }
}
