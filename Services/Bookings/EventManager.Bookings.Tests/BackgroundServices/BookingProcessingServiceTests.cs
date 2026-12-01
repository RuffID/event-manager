using EventManager.Bookings.Api.BackgroundServices;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using EventManager.Bookings.Api.Tests.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventManager.Bookings.Api.Tests.BackgroundServices
{
    public class BookingProcessingServiceTests
    {
        [Fact]
        public async Task StopAsync_CompletesExecution_WhenServiceIsCancelled()
        {
            // Arrange
            CancellableBookingProcessingDelay processingDelay =
                new CancellableBookingProcessingDelay();
            using ServiceTestContext database = new ServiceTestContext(processingDelay);
            Guid eventId = Guid.NewGuid();
            await database.BookingService.CreateBookingAsync(eventId, Guid.NewGuid(), cancellationToken: TestContext.Current.CancellationToken);
            using BookingProcessingService service = new BookingProcessingService(
                database.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<BookingProcessingService>.Instance);
            using CancellationTokenSource cancellationTokenSource =
                new CancellationTokenSource(TimeSpan.FromSeconds(2));

            // Act
            await service.StartAsync(CancellationToken.None);
            await processingDelay.Started.WaitAsync(cancellationTokenSource.Token);
            await service.StopAsync(CancellationToken.None);

            // Assert
            Task? executeTask = service.ExecuteTask;
            Assert.NotNull(executeTask);
            Assert.True(executeTask.IsCompletedSuccessfully);
            database.Context.ChangeTracker.Clear();
            Booking storedBooking = await database.Context.Bookings.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(BookingStatus.Pending, storedBooking.Status);
            Assert.Null(storedBooking.ProcessedAt);
        }

        [Fact]
        public async Task ExecuteAsync_ContinuesProcessing_WhenBatchScopeCreationFails()
        {
            // Arrange
            CancellableBookingProcessingDelay processingDelay = new CancellableBookingProcessingDelay();
            using ServiceTestContext database = new ServiceTestContext(processingDelay);
            Guid eventId = Guid.NewGuid();
            await database.BookingService.CreateBookingAsync(eventId, Guid.NewGuid(), cancellationToken: TestContext.Current.CancellationToken);
            FailingOnceScopeFactory scopeFactory = new FailingOnceScopeFactory(
                database.ServiceProvider.GetRequiredService<IServiceScopeFactory>());
            using BookingProcessingService service = new BookingProcessingService(
                scopeFactory, NullLogger<BookingProcessingService>.Instance);
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            // Act
            try
            {
                await service.StartAsync(CancellationToken.None);
                await processingDelay.Started.WaitAsync(timeout.Token);
            }
            finally
            {
                await service.StopAsync(CancellationToken.None);
            }

            // Assert
            Assert.True(scopeFactory.CallCount >= 2);
            Assert.NotNull(service.ExecuteTask);
            Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
        }

        private class FailingOnceScopeFactory(IServiceScopeFactory inner) : IServiceScopeFactory
        {
            private int _callCount;

            public int CallCount => Volatile.Read(ref _callCount);

            public IServiceScope CreateScope()
            {
                if (Interlocked.Increment(ref _callCount) == 1)
                    throw new InvalidOperationException("Scope creation failed.");

                return inner.CreateScope();
            }
        }

        private class CancellableBookingProcessingDelay : IBookingProcessingDelay
        {
            private readonly TaskCompletionSource<bool> _started =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Started => _started.Task;

            public async Task WaitAsync(CancellationToken cancellationToken)
            {
                _started.TrySetResult(true);
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
        }
    }
}
