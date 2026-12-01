using EventManager.Bookings.Application.Models.Results;
using EventManager.Bookings.Application.Services;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Bookings.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventManager.Bookings.Application.Tests.Services.Bookings;

public class BookingCancellationTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Cancel_OwnerOrAdminCancelsOnceAndKeepsProcessingTime(bool isAdmin, bool confirmed)
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        if (confirmed)
        {
            booking.Confirm();
        }

        Guid actorId = booking.UserId;
        if (isAdmin)
        {
            actorId = Guid.NewGuid();
        }

        DateTime? processedAt = booking.ProcessedAt;
        RecordingBookingRepository bookings = new RecordingBookingRepository { Booking = booking };
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        RecordingLogger<BookingService> logger = new RecordingLogger<BookingService>();
        BookingService service = new BookingService(bookings, work, logger);
        CancellationToken token = TestContext.Current.CancellationToken;

        // Act
        ServiceResult result = await service.CancelBookingAsync(booking.Id, actorId, isAdmin, token);

        // Assert
        Assert.True(result.Success);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(processedAt, booking.ProcessedAt);
        Assert.Equal(token, Assert.Single(work.SavedTokens));
        Assert.Contains(actorId.ToString(), Assert.Single(logger.Entries).Message);

        // Act
        ServiceResult repeated = await service.CancelBookingAsync(booking.Id, actorId, isAdmin, token);
        RecordingBookingConfirmedPublisher publisher = new();
        BookingProcessing processing = new BookingProcessing(bookings, work, publisher, NullLogger<BookingProcessing>.Instance);
        await processing.ProcessBookingAsync(booking.Id, token);
        await processing.RejectBookingAfterFailureAsync(booking.Id);

        // Assert
        Assert.False(repeated.Success);
        Assert.Equal(ServiceErrorType.Conflict, Assert.IsType<ServiceError>(repeated.Error).Type);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Single(work.SavedTokens);
        Assert.Empty(publisher.Published);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Access_ForeignUserCannotReadOrCancelBooking(bool cancel)
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        RecordingBookingRepository bookings = new RecordingBookingRepository { Booking = booking };
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        RecordingLogger<BookingService> logger = new RecordingLogger<BookingService>();
        BookingService service = new BookingService(bookings, work, logger);
        Guid actorId = Guid.NewGuid();
        Func<Task> action;
        if (cancel)
        {
            action = () => service.CancelBookingAsync(booking.Id, actorId, false, TestContext.Current.CancellationToken);
        }
        else
        {
            action = () => service.GetBookingByIdAsync(booking.Id, actorId, false, TestContext.Current.CancellationToken);
        }

        // Act
        Exception? error = await Record.ExceptionAsync(action);

        // Assert
        Assert.IsType<BookingAccessDeniedException>(error);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Empty(work.SavedTokens);
        Assert.Equal(LogLevel.Warning, Assert.Single(logger.Entries).Level);
        Assert.Contains(actorId.ToString(), Assert.Single(logger.Entries).Message);
    }

    [Fact]
    public async Task Cancel_RejectedBookingDoesNotSave()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        booking.Reject();
        RecordingBookingRepository bookings = new RecordingBookingRepository { Booking = booking };
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingService service = new BookingService(bookings, work, NullLogger<BookingService>.Instance);

        // Act
        ServiceResult result = await service.CancelBookingAsync(booking.Id, booking.UserId, false, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(ServiceErrorType.Conflict, Assert.IsType<ServiceError>(result.Error).Type);
        Assert.Equal(BookingStatus.Rejected, booking.Status);
        Assert.Empty(work.SavedTokens);
    }

    [Fact]
    public async Task Cancel_SaveFailureDoesNotLogSuccess()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        InvalidOperationException failure = new InvalidOperationException("Save failed.");
        RecordingUnitOfWork work = new RecordingUnitOfWork { SaveError = failure };
        RecordingLogger<BookingService> logger = new RecordingLogger<BookingService>();
        BookingService service = new BookingService(
            new RecordingBookingRepository { Booking = booking }, work, logger);

        // Act
        Func<Task> action = () => service.CancelBookingAsync(booking.Id, booking.UserId, false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(action));
        Assert.Single(work.SavedTokens);
        Assert.Empty(logger.Entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_MissingBookingOrMissingActorDoesNotSave(bool missingActor)
    {
        // Arrange
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        RecordingBookingRepository bookings = new RecordingBookingRepository();
        BookingService service = new BookingService(bookings, work, NullLogger<BookingService>.Instance);
        Guid userId = Guid.NewGuid();
        ServiceErrorType expected = ServiceErrorType.NotFound;
        if (missingActor)
        {
            userId = Guid.Empty;
            expected = ServiceErrorType.Unauthorized;
        }

        // Act
        ServiceResult result = await service.CancelBookingAsync(Guid.NewGuid(), userId, false, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(expected, Assert.IsType<ServiceError>(result.Error).Type);
        Assert.Empty(work.SavedTokens);
    }

}
