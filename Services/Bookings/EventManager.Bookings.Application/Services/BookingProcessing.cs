using EventManager.Bookings.Application.Abstractions.Messaging;
using EventManager.Bookings.Application.Abstractions.Persistence;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Contracts;
using Microsoft.Extensions.Logging;

namespace EventManager.Bookings.Application.Services
{
    /// <summary>Выполняет обработку брони и компенсацию после ошибки в переданной единице работы.</summary>
    /// <param name="bookingRepository">Репозиторий бронирований текущего scope.</param>
    /// <param name="unitOfWork">Общая граница сохранения изменений.</param>
    /// <param name="publisher">Издатель подтверждений брони.</param>
    /// <param name="logger">Сервис журналирования.</param>
    public class BookingProcessing(
        IBookingRepository bookingRepository,
        IUnitOfWork unitOfWork,
        IBookingConfirmedPublisher publisher,
        ILogger<BookingProcessing> logger)
    {
        /// <summary>Получает материализованные идентификаторы ожидающих бронирований в текущей единице работы.</summary>
        /// <param name="cancellationToken">Токен отмены выборки.</param>
        /// <returns>Идентификаторы, доступные после освобождения текущего scope.</returns>
        public Task<IReadOnlyList<Guid>> GetPendingBookingIdsAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return bookingRepository.GetPendingIdsAsync(cancellationToken);
        }

        /// <summary>Подтверждает ожидающую бронь и после сохранения публикует событие.</summary>
        /// <param name="bookingId">Идентификатор брони.</param>
        /// <param name="cancellationToken">Токен отмены операции.</param>
        public async Task ProcessBookingAsync(Guid bookingId, CancellationToken cancellationToken)
        {
            SemaphoreSlim bookingSemaphore = BookingSynchronization.GetBookingSemaphore(bookingId);
            await bookingSemaphore.WaitAsync(cancellationToken);

            try
            {
                Booking? booking = await bookingRepository.GetByIdForUpdateAsync(bookingId, cancellationToken);
                if (booking is null || booking.Status != BookingStatus.Pending)
                {
                    return;
                }

                booking.Confirm();
                await unitOfWork.SaveChangesAsync(cancellationToken);

                BookingConfirmed confirmation = new(booking.Id, booking.EventId, booking.UserId,
                    Quantity: 1, ConfirmedAt: booking.ProcessedAt!.Value);
                await publisher.PublishAsync(confirmation, cancellationToken);

                logger.LogInformation("Booking {BookingId} processed with status {Status}.", bookingId, booking.Status);
            }
            finally
            {
                bookingSemaphore.Release();
            }
        }

        /// <summary>В отдельной единице работы отклоняет ожидающую бронь после ошибки.</summary>
        /// <param name="bookingId">Идентификатор брони.</param>
        public async Task RejectBookingAfterFailureAsync(Guid bookingId)
        {
            SemaphoreSlim bookingSemaphore = BookingSynchronization.GetBookingSemaphore(bookingId);
            await bookingSemaphore.WaitAsync(CancellationToken.None);

            try
            {
                Booking? booking = await bookingRepository.GetByIdForUpdateAsync(bookingId, CancellationToken.None);
                if (booking is null || booking.Status != BookingStatus.Pending)
                {
                    return;
                }

                booking.Reject();

                await unitOfWork.SaveChangesAsync(CancellationToken.None);
                logger.LogWarning("Booking {BookingId} rejected after processing failure.", booking.Id);
            }
            finally
            {
                bookingSemaphore.Release();
            }
        }
    }
}
