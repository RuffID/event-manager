using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Application.Models.Dtos;
using EventManager.Bookings.Application.Models.Results;
using EventManager.Bookings.Application.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventManager.Bookings.Api.Tests.Services
{
    public class ServiceCancellationTests
    {
        [Theory]
        [InlineData("create-booking")]
        [InlineData("get-booking")]
        public async Task Service_StopsWithoutChangingData_WhenTokenIsCancelled(string operation)
        {
            // Arrange
            using ServiceTestContext database = new ServiceTestContext();
            Guid eventId = Guid.NewGuid();
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            CancellationToken token = cancellation.Token;
            // Act
            Task action = operation switch
            {
                "create-booking" => database.BookingService.CreateBookingAsync(eventId, Guid.NewGuid(), token),
                "get-booking" => database.BookingService.GetBookingByIdAsync(Guid.NewGuid(), Guid.NewGuid(), true, token),
                _ => throw new ArgumentOutOfRangeException(nameof(operation))
            };

            // Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => action);
            database.Context.ChangeTracker.Clear();
            Assert.Empty(database.Context.Bookings);
        }

        [Fact]
        public async Task CreateBooking_CancelsSemaphoreWait_WithoutInterferingWithOtherRequests()
        {
            // Arrange
            BlockingSaveInterceptor interceptor = new BlockingSaveInterceptor();
            using ServiceTestContext database = new ServiceTestContext(interceptor: interceptor);
            Guid eventId = Guid.NewGuid();
            using IServiceScope secondScope = database.ServiceProvider.CreateScope();
            IBookingService secondService = secondScope.ServiceProvider.GetRequiredService<IBookingService>();
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Task<ServiceResult<BookingInfo>> firstRequest = database.BookingService.CreateBookingAsync(eventId, Guid.NewGuid(), timeout.Token);

            // Act
            try
            {
                await interceptor.Started.WaitAsync(timeout.Token);
                Task<ServiceResult<BookingInfo>> secondRequest = secondService.CreateBookingAsync(eventId, Guid.NewGuid(), cancellation.Token);
                cancellation.Cancel();

                // Assert
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondRequest.WaitAsync(timeout.Token));
                Assert.False(firstRequest.IsCompleted);
                Assert.Equal(timeout.Token, interceptor.ReceivedToken);
            }
            finally
            {
                interceptor.Release();
                await firstRequest;
            }

            // Arrange
            using IServiceScope thirdScope = database.ServiceProvider.CreateScope();
            IBookingService thirdService = thirdScope.ServiceProvider.GetRequiredService<IBookingService>();

            // Act
            ServiceResult<BookingInfo> thirdResult = await thirdService.CreateBookingAsync(eventId, Guid.NewGuid(), timeout.Token);

            // Assert
            Assert.True((await firstRequest).Success);
            Assert.True(thirdResult.Success);
            database.Context.ChangeTracker.Clear();
            Assert.Equal(2, await database.Context.Bookings.CountAsync(TestContext.Current.CancellationToken));
        }

        private class BlockingSaveInterceptor : SaveChangesInterceptor
        {
            private readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource<bool> _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task Started => _started.Task;

            public CancellationToken ReceivedToken { get; private set; }

            public void Release() => _released.TrySetResult(true);

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                if (eventData.Context!.ChangeTracker.Entries<Booking>().Any(entry => entry.State == EntityState.Added))
                {
                    ReceivedToken = cancellationToken;
                    _started.TrySetResult(true);
                    await _released.Task.WaitAsync(cancellationToken);
                }

                return result;
            }
        }
    }
}
