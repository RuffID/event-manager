using EventManager.Bookings.Application.Services;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventManager.Bookings.Application.Tests.Services;

public class BookingProcessingPortTests
{
    private readonly RecordingBookingConfirmedPublisher _publisher = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetPendingBookingIds_ReturnsSelectionWithCallerTokenWithoutSaving(bool empty)
    {
        // Arrange
        List<Guid> expectedIds = [];
        if (!empty)
        {
            expectedIds.Add(Guid.NewGuid());
            expectedIds.Add(Guid.NewGuid());
        }

        RecordingBookingRepository bookings = new RecordingBookingRepository { PendingIds = expectedIds };
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingProcessing processing = CreateProcessing(bookings, work);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IReadOnlyList<Guid> actualIds = await processing.GetPendingBookingIdsAsync(cancellation.Token);

        // Assert
        Assert.Equal(expectedIds, actualIds);
        Assert.Equal(("pending", Guid.Empty, cancellation.Token), Assert.Single(bookings.Calls));
        Assert.Empty(work.SavedTokens);
    }

    [Fact]
    public async Task GetPendingBookingIds_StopsBeforeReadingWhenCancelled()
    {
        // Arrange
        RecordingBookingRepository bookings = new RecordingBookingRepository { PendingIds = [] };
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingProcessing processing = CreateProcessing(bookings, work);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        // Act
        Func<Task> action = () => processing.GetPendingBookingIdsAsync(cancellation.Token);

        // Assert
        OperationCanceledException exception = await Assert.ThrowsAsync<OperationCanceledException>(action);
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Empty(bookings.Calls);
        Assert.Empty(work.SavedTokens);
    }

    [Fact]
    public async Task ProcessBooking_SavesAndPublishesConfirmedBookingWithCallerToken()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        RecordingBookingRepository bookings = new RecordingBookingRepository { Booking = booking };

        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingProcessing processing = CreateProcessing(bookings, work);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        await processing.ProcessBookingAsync(booking.Id, cancellation.Token);

        // Assert
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.NotNull(booking.ProcessedAt);
        Assert.Equal(("update", booking.Id, cancellation.Token), Assert.Single(bookings.Calls));
        Assert.Equal(cancellation.Token, Assert.Single(work.SavedTokens));
        BookingConfirmed confirmation = new(booking.Id, eventId, booking.UserId, 1, booking.ProcessedAt.Value);
        Assert.Equal((confirmation, cancellation.Token), Assert.Single(_publisher.Published));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(BookingStatus.Confirmed, false)]
    [InlineData(BookingStatus.Rejected, false)]
    [InlineData(null, true)]
    [InlineData(BookingStatus.Confirmed, true)]
    [InlineData(BookingStatus.Rejected, true)]
    public async Task CompletedOrMissingBooking_DoesNotSave(BookingStatus? status, bool compensate)
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        RecordingBookingRepository bookings = new RecordingBookingRepository();
        if (status == BookingStatus.Confirmed)
        {
            booking.Confirm();
            bookings.Booking = booking;
        }
        else if (status == BookingStatus.Rejected)
        {
            booking.Reject();
            bookings.Booking = booking;
        }

        DateTime? processedAt = booking.ProcessedAt;
        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingProcessing processing = CreateProcessing(bookings, work);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        if (compensate)
        {
            await processing.RejectBookingAfterFailureAsync(booking.Id);
        }
        else
        {
            await processing.ProcessBookingAsync(booking.Id, cancellation.Token);
        }

        // Assert
        Assert.Equal(processedAt, booking.ProcessedAt);
        if (status.HasValue)
        {
            Assert.Equal(status.Value, booking.Status);
        }

        Assert.Empty(work.SavedTokens);
        Assert.Equal(booking.Id, Assert.Single(bookings.Calls).Id);
        Assert.Empty(_publisher.Published);
    }

    [Fact]
    public async Task Compensation_RejectsAndSavesOnce()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        RecordingBookingRepository bookings = new RecordingBookingRepository { Booking = booking };

        RecordingUnitOfWork work = new RecordingUnitOfWork();
        BookingProcessing processing = CreateProcessing(bookings, work);

        // Act
        await processing.RejectBookingAfterFailureAsync(booking.Id);

        // Assert
        Assert.Equal(BookingStatus.Rejected, booking.Status);
        Assert.NotNull(booking.ProcessedAt);
        Assert.Equal(("update", booking.Id, CancellationToken.None), Assert.Single(bookings.Calls));
        Assert.Equal(CancellationToken.None, Assert.Single(work.SavedTokens));

        // Arrange
        DateTime? processedAt = booking.ProcessedAt;

        // Act
        await processing.RejectBookingAfterFailureAsync(booking.Id);

        // Assert
        Assert.Equal(processedAt, booking.ProcessedAt);
        Assert.Single(work.SavedTokens);
        Assert.Equal(2, bookings.Calls.Count);
        Assert.Empty(_publisher.Published);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveFailure_IsPropagatedFromProcessingAndCompensation(bool compensate)
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        Booking booking = new Booking(eventId, Guid.NewGuid());
        RecordingBookingRepository bookings = new RecordingBookingRepository { Booking = booking };
        InvalidOperationException failure = new InvalidOperationException("Save failed.");
        RecordingUnitOfWork work = new RecordingUnitOfWork { SaveError = failure };
        BookingProcessing processing = CreateProcessing(bookings, work);

        // Act
        Func<Task> action;
        if (compensate)
        {
            action = () => processing.RejectBookingAfterFailureAsync(booking.Id);
        }
        else
        {
            action = () => processing.ProcessBookingAsync(booking.Id, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(action));
        Assert.Single(work.SavedTokens);
        Assert.Empty(_publisher.Published);
    }

    private BookingProcessing CreateProcessing(RecordingBookingRepository bookings,
        RecordingUnitOfWork work)
    {
        return new BookingProcessing(bookings, work, _publisher, NullLogger<BookingProcessing>.Instance);
    }

}
