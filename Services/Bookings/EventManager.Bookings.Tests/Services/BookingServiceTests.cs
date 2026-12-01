using EventManager.Bookings.Domain.Exceptions;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Bookings.Application.Models.Dtos;
using EventManager.Bookings.Application.Models.Results;
using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Application.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventManager.Bookings.Api.Tests.Services
{
    public class BookingServiceTests : IDisposable
    {
        private readonly ServiceTestContext _database = new();

        [Fact]
        public async Task GetBookingByIdAsync_ReturnsBooking_WhenBookingExists()
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking storedBooking = new Booking(eventId, Guid.NewGuid());
            await SeedBookingAsync(storedBooking);
            IBookingService service = _database.BookingService;

            // Act
            ServiceResult<BookingInfo> result =
                await service.GetBookingByIdAsync(storedBooking.Id, Guid.NewGuid(), true, cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            Assert.True(result.Success);
            Assert.Null(result.Error);
            BookingInfo booking = Assert.IsType<BookingInfo>(result.Data);
            Assert.Equal(storedBooking.Id, booking.Id);
            Assert.Equal(storedBooking.EventId, booking.EventId);
            Assert.Equal(storedBooking.Status, booking.Status);
            Assert.Equal(storedBooking.CreatedAt, booking.CreatedAt);
            Assert.Equal(storedBooking.ProcessedAt, booking.ProcessedAt);
        }

        [Fact]
        public async Task GetBookingByIdAsync_ReturnsConfirmedStatus_WhenBookingWasConfirmed()
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking storedBooking = new Booking(eventId, Guid.NewGuid());
            storedBooking.Confirm();
            await SeedBookingAsync(storedBooking);
            IBookingService service = _database.BookingService;

            // Act
            ServiceResult<BookingInfo> result =
                await service.GetBookingByIdAsync(storedBooking.Id, Guid.NewGuid(), true, cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            BookingInfo booking = Assert.IsType<BookingInfo>(result.Data);
            Assert.Equal(BookingStatus.Confirmed, booking.Status);
            Assert.NotNull(booking.ProcessedAt);
        }

        [Fact]
        public async Task GetBookingByIdAsync_ReturnsRejectedStatus_WhenBookingWasRejected()
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking storedBooking = new Booking(eventId, Guid.NewGuid());
            storedBooking.Reject();
            await SeedBookingAsync(storedBooking);
            IBookingService service = _database.BookingService;

            // Act
            ServiceResult<BookingInfo> result =
                await service.GetBookingByIdAsync(storedBooking.Id, Guid.NewGuid(), true, cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            BookingInfo booking = Assert.IsType<BookingInfo>(result.Data);
            Assert.Equal(BookingStatus.Rejected, booking.Status);
            Assert.NotNull(booking.ProcessedAt);
        }

        [Fact]
        public async Task GetBookingByIdAsync_ReturnsNotFound_WhenBookingDoesNotExist()
        {
            // Arrange
            IBookingService service = _database.BookingService;

            // Act
            ServiceResult<BookingInfo> result =
                await service.GetBookingByIdAsync(Guid.NewGuid(), Guid.NewGuid(), true, cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            Assert.False(result.Success);
            Assert.Null(result.Data);
            ServiceError error = Assert.IsType<ServiceError>(result.Error);
            Assert.Equal(ServiceErrorType.NotFound, error.Type);
        }

        private async Task SeedBookingAsync(Booking booking)
        {
            _database.Context.Bookings.Add(booking);
            await _database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
            _database.Context.ChangeTracker.Clear();
        }

        public void Dispose() => _database.Dispose();
    }
}
