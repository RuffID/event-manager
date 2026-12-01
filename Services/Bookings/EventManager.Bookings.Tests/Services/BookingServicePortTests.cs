using EventManager.Bookings.Application.Models.Dtos;
using EventManager.Bookings.Application.Models.Results;
using EventManager.Bookings.Application.Services;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Bookings.Domain.Exceptions;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventManager.Bookings.Application.Tests.Services;

public class BookingServicePortTests
{
    [Fact]
    public async Task CreateBooking_AddsPendingBookingAndSavesWithCallerToken()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        RecordingBookingRepository bookings = new RecordingBookingRepository();
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        RecordingLogger<BookingService> logger = new RecordingLogger<BookingService>();
        BookingService service = new BookingService(bookings, work, logger);
        Guid userId = Guid.NewGuid();
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        ServiceResult<BookingInfo> result = await service.CreateBookingAsync(eventId, userId, cancellation.Token);

        // Assert
        Assert.True(result.Success);
        Assert.Null(result.Error);
        Booking added = Assert.IsType<Booking>(bookings.Added);
        BookingInfo dto = Assert.IsType<BookingInfo>(result.Data);
        Assert.Equal(added.Id, dto.Id);
        Assert.Equal(eventId, dto.EventId);
        Assert.Equal(userId, dto.UserId);
        Assert.Equal(userId, added.UserId);
        Assert.Equal(BookingStatus.Pending, dto.Status);
        Assert.Equal(added.CreatedAt, dto.CreatedAt);
        Assert.Null(dto.ProcessedAt);
        Assert.Equal((userId, cancellation.Token), Assert.Single(bookings.CountCalls));
        Assert.Contains(userId.ToString(), Assert.Single(logger.Entries).Message);
        Assert.Equal(cancellation.Token, Assert.Single(work.SavedTokens));
    }

    [Fact]
    public async Task CreateBooking_SaveFailurePropagatesAndReleasesSemaphore()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        RecordingBookingRepository bookings = new RecordingBookingRepository();
        InvalidOperationException failure = new InvalidOperationException("Save failed.");
        RecordingUnitOfWork work = new RecordingUnitOfWork { SaveError = failure };
        BookingService service = new BookingService(bookings, work, NullLogger<BookingService>.Instance);
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        // Act
        Func<Task> action = () => service.CreateBookingAsync(eventId, Guid.NewGuid(), timeout.Token);

        // Assert
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(action));
        Assert.Equal(timeout.Token, Assert.Single(work.SavedTokens));
        Assert.NotNull(bookings.Added);

        // Arrange
        work.SaveError = null;

        // Act
        ServiceResult<BookingInfo> next = await service.CreateBookingAsync(eventId, Guid.NewGuid(), timeout.Token);

        // Assert
        Assert.True(next.Success);
        Assert.Equal(eventId, Assert.IsType<BookingInfo>(next.Data).EventId);
        Assert.Equal(2, work.SavedTokens.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetBooking_ForwardsIdAndTokenWithoutSaving(bool exists)
    {
        // Arrange
        Booking expected = new Booking(Guid.NewGuid(), Guid.NewGuid());
        RecordingBookingRepository bookings = new RecordingBookingRepository();
        if (exists)
        {
            expected.Confirm();
            bookings.Booking = expected;
        }

        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingService service = new BookingService(bookings, work, NullLogger<BookingService>.Instance);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        ServiceResult<BookingInfo> result = await service.GetBookingByIdAsync(expected.Id, Guid.NewGuid(), true, cancellation.Token);

        // Assert
        Assert.Equal(exists, result.Success);
        if (exists)
        {
            BookingInfo dto = Assert.IsType<BookingInfo>(result.Data);
            Assert.Equal(expected.Id, dto.Id);
            Assert.Equal(expected.EventId, dto.EventId);
            Assert.Equal(BookingStatus.Confirmed, dto.Status);
            Assert.Equal(expected.ProcessedAt, dto.ProcessedAt);
            Assert.Null(result.Error);
        }
        else
        {
            Assert.Null(result.Data);
            Assert.Equal(ServiceErrorType.NotFound, Assert.IsType<ServiceError>(result.Error).Type);
        }

        Assert.Equal(("read", expected.Id, cancellation.Token), Assert.Single(bookings.Calls));
        Assert.Empty(work.SavedTokens);
    }

}
