using EventManager.Bookings.Api.BackgroundServices;
using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Bookings.Application.Models.Dtos;
using EventManager.Bookings.Application.Models.Results;
using EventManager.Bookings.Application.Services;
using EventManager.Bookings.Api.Tests.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EventManager.Bookings.Api.Tests.BackgroundServices
{
    public class BookingProcessorTests
    {
        [Fact]
        public async Task ProcessPendingBookingsAsync_ConfirmsAndStoresBooking_WhenBookingIsPending()
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking booking = new Booking(eventId, Guid.NewGuid());
            using ServiceTestContext database = new ServiceTestContext(new ImmediateBookingProcessingDelay());
            await SeedAsync(database, booking);
            BookingProcessor processor = database.BookingProcessor;

            // Act
            await processor.ProcessPendingBookingsAsync(TestContext.Current.CancellationToken);

            // Assert
            Booking storedBooking = await database.Context.Bookings.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(BookingStatus.Confirmed, storedBooking.Status);
            Assert.NotNull(storedBooking.ProcessedAt);
            Assert.Equal(booking.Id, storedBooking.Id);
        }

        [Fact]
        public async Task ProcessPendingBookingsAsync_RejectsBookingAndAllowsAnotherBooking_WhenProcessingFails()
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking booking = new Booking(eventId, Guid.NewGuid());
            using ServiceTestContext database = new ServiceTestContext(new FailingBookingProcessingDelay());
            await SeedAsync(database, booking);
            BookingProcessor processor = database.BookingProcessor;

            // Act
            await processor.ProcessPendingBookingsAsync(TestContext.Current.CancellationToken);

            // Assert
            Booking storedBooking = await database.Context.Bookings.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(BookingStatus.Rejected, storedBooking.Status);
            Assert.NotNull(storedBooking.ProcessedAt);

            // Arrange
            IBookingService bookingService = database.BookingService;

            // Act
            ServiceResult<BookingInfo> result =
                await bookingService.CreateBookingAsync(eventId, Guid.NewGuid(), cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            Assert.True(result.Success);
            Assert.IsType<BookingInfo>(result.Data);
            database.Context.ChangeTracker.Clear();
        }

        [Fact]
        public async Task ProcessPendingBookingsAsync_ThrowsOperationCanceledException_WhenCancellationIsRequested()
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking booking = new Booking(eventId, Guid.NewGuid());
            using ServiceTestContext database = new ServiceTestContext(new ImmediateBookingProcessingDelay());
            await SeedAsync(database, booking);
            BookingProcessor processor = database.BookingProcessor;
            using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            // Act
            Task action = processor.ProcessPendingBookingsAsync(cancellationTokenSource.Token);

            // Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => action);
            Booking storedBooking = await database.Context.Bookings.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(BookingStatus.Pending, storedBooking.Status);
            Assert.Null(storedBooking.ProcessedAt);
        }

        [Fact]
        public async Task ProcessPendingBookingsAsync_StartsPendingBookingsInParallel()
        {
            // Arrange
            const int bookingCount = 3;
            Guid eventId = Guid.NewGuid();
            List<Booking> bookings = new List<Booking>();

            for (int index = 0; index < bookingCount; index++)
            {
                Booking booking = new Booking(eventId, Guid.NewGuid());
                bookings.Add(booking);
            }

            CoordinatedBookingProcessingDelay processingDelay =
                new CoordinatedBookingProcessingDelay(bookingCount);
            using ServiceTestContext database = new ServiceTestContext(processingDelay);
            await SeedAsync(database, bookings.ToArray());
            BookingProcessor processor = database.BookingProcessor;
            using CancellationTokenSource cancellationTokenSource =
                new CancellationTokenSource(TimeSpan.FromSeconds(2));

            // Act
            Task processingTask = processor.ProcessPendingBookingsAsync(
                cancellationTokenSource.Token);

            await processingDelay.AllCallsStarted.WaitAsync(cancellationTokenSource.Token);
            await processingTask;

            // Assert
            Assert.All(
                await database.Context.Bookings.ToListAsync(TestContext.Current.CancellationToken),
                booking => Assert.Equal(BookingStatus.Confirmed, booking.Status));
        }

        [Fact]
        public async Task ProcessPendingBookingsAsync_RejectsEachBooking_WhenParallelProcessingFails()
        {
            // Arrange
            const int bookingCount = 3;
            Guid eventId = Guid.NewGuid();
            Booking[] bookings = Enumerable.Range(0, bookingCount)
                .Select(_ => new Booking(eventId, Guid.NewGuid())).ToArray();
            CoordinatedBookingProcessingDelay processingDelay = new CoordinatedBookingProcessingDelay(bookingCount, true);
            using ServiceTestContext database = new ServiceTestContext(processingDelay);
            await SeedAsync(database, bookings);
            using CancellationTokenSource cancellationTokenSource =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));

            // Act
            await database.BookingProcessor.ProcessPendingBookingsAsync(cancellationTokenSource.Token);
            await database.BookingProcessor.ProcessPendingBookingsAsync(cancellationTokenSource.Token);

            // Assert
            Assert.Equal(bookingCount, processingDelay.CallCount);
            List<Booking> storedBookings = await database.Context.Bookings.ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(bookingCount, storedBookings.Count);
            Assert.All(storedBookings, booking =>
            {
                Assert.Equal(BookingStatus.Rejected, booking.Status);
                Assert.NotNull(booking.ProcessedAt);
            });
        }

        [Fact]
        public async Task ProcessPendingBookingsAsync_ProcessesEachBookingOnce_WhenRunsOverlap()
        {
            // Arrange
            const int bookingCount = 3;
            Guid eventId = Guid.NewGuid();
            Booking[] bookings = Enumerable.Range(0, bookingCount)
                .Select(_ => new Booking(eventId, Guid.NewGuid())).ToArray();
            CoordinatedBookingProcessingDelay processingDelay = new CoordinatedBookingProcessingDelay(bookingCount);
            using ServiceTestContext database = new ServiceTestContext(processingDelay);
            await SeedAsync(database, bookings);
            using CancellationTokenSource cancellationTokenSource =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));

            // Act
            Task firstRun = database.BookingProcessor.ProcessPendingBookingsAsync(cancellationTokenSource.Token);
            Task secondRun = database.BookingProcessor.ProcessPendingBookingsAsync(cancellationTokenSource.Token);
            await Task.WhenAll(firstRun, secondRun);

            // Assert
            Assert.Equal(bookingCount, processingDelay.CallCount);
            Assert.All(await database.Context.Bookings.ToListAsync(TestContext.Current.CancellationToken),
                booking => Assert.Equal(BookingStatus.Confirmed, booking.Status));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ProcessPendingBookingsAsync_HandlesSaveFailure_AndCanProcessNextBatch(bool failCompensation)
        {
            // Arrange
            Guid eventId = Guid.NewGuid();
            Booking booking = new Booking(eventId, Guid.NewGuid());
            FailingBookingSaveInterceptor interceptor = new FailingBookingSaveInterceptor(failCompensation);
            using ServiceTestContext database = new ServiceTestContext(new ImmediateBookingProcessingDelay(), interceptor);
            await SeedAsync(database, booking);

            // Act
            await database.BookingProcessor.ProcessPendingBookingsAsync(TestContext.Current.CancellationToken);

            // Assert
            Booking storedBooking = await database.Context.Bookings.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(failCompensation ? BookingStatus.Pending : BookingStatus.Rejected, storedBooking.Status);
            Assert.Equal(failCompensation ? 2 : 1, interceptor.FailureCount);

            // Arrange
            database.Context.ChangeTracker.Clear();

            // Act
            await database.BookingProcessor.ProcessPendingBookingsAsync(TestContext.Current.CancellationToken);

            // Assert
            storedBooking = await database.Context.Bookings.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(failCompensation ? BookingStatus.Confirmed : BookingStatus.Rejected, storedBooking.Status);
        }

        private class FailingBookingSaveInterceptor(bool failCompensation) : SaveChangesInterceptor
        {
            private bool _confirmationFailed;
            private bool _compensationFailed;

            public int FailureCount { get; private set; }

            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                BookingsDbContext context = (BookingsDbContext)eventData.Context!;
                BookingStatus? status = context.ChangeTracker.Entries<Booking>()
                    .Where(entry => entry.State == EntityState.Modified)
                    .Select(entry => (BookingStatus?)entry.Entity.Status)
                    .FirstOrDefault();

                if (status == BookingStatus.Confirmed && !_confirmationFailed)
                {
                    _confirmationFailed = true;
                    FailureCount++;
                    throw new DbUpdateException("Confirmation save failed.");
                }

                if (status == BookingStatus.Rejected && failCompensation && !_compensationFailed)
                {
                    _compensationFailed = true;
                    FailureCount++;
                    throw new DbUpdateException("Compensation save failed.");
                }

                return ValueTask.FromResult(result);
            }
        }

        private static async Task SeedAsync(ServiceTestContext database, params Booking[] bookings)
        {
            database.Context.Bookings.AddRange(bookings);
            await database.Context.SaveChangesAsync();
            database.Context.ChangeTracker.Clear();
        }

        private class ImmediateBookingProcessingDelay : IBookingProcessingDelay
        {
            public Task WaitAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }
        }

        private class FailingBookingProcessingDelay : IBookingProcessingDelay
        {
            public Task WaitAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromException(new InvalidOperationException("Processing failed."));
            }
        }

        private class CoordinatedBookingProcessingDelay(int expectedCalls, bool fail = false)
            : IBookingProcessingDelay
        {
            private readonly TaskCompletionSource<bool> _allCallsStarted =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _callCount;

            public Task AllCallsStarted => _allCallsStarted.Task;

            public int CallCount => Volatile.Read(ref _callCount);

            public async Task WaitAsync(CancellationToken cancellationToken)
            {
                if (Interlocked.Increment(ref _callCount) == expectedCalls)
                    _allCallsStarted.TrySetResult(true);

                await _allCallsStarted.Task.WaitAsync(cancellationToken);

                if (fail)
                    throw new InvalidOperationException("Processing failed.");
            }
        }
    }
}
