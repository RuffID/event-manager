using EventManager.Bookings.Application.Abstractions.Messaging;
using EventManager.Bookings.Application.Tests.Services;
using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Application.Services;
using EventManager.Bookings.Api.BackgroundServices;
using EventManager.Bookings.Api.Extensions;
using EventManager.Bookings.Application.Extensions;
using EventManager.Bookings.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;

namespace EventManager.Bookings.Api.Tests.Services
{
    internal class ServiceTestContext : IDisposable
    {
        private readonly IServiceScope _scope;

        public ServiceTestContext(IBookingProcessingDelay? processingDelay = null, IInterceptor? interceptor = null)
        {
            string databaseName = Guid.NewGuid().ToString();
            ServiceCollection services = new ServiceCollection();
            services.AddDbContext<BookingsDbContext>(options =>
            {
                options.UseInMemoryDatabase(databaseName);
                if (interceptor is not null)
                {
                    options.AddInterceptors(interceptor);
                }
            });
            services.AddLogging();
            services.AddRepositories();
            services.AddSingleton<IBookingConfirmedPublisher, RecordingBookingConfirmedPublisher>();
            services.AddApplication();
            services.AddBookingProcessingHosting();

            if (processingDelay is not null)
            {
                services.Replace(ServiceDescriptor.Singleton(processingDelay));
            }

            ServiceProvider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
            _scope = ServiceProvider.CreateScope();
        }

        public ServiceProvider ServiceProvider { get; }

        public BookingsDbContext Context => _scope.ServiceProvider.GetRequiredService<BookingsDbContext>();

        public IBookingService BookingService => _scope.ServiceProvider.GetRequiredService<IBookingService>();

        public BookingProcessor BookingProcessor => ServiceProvider.GetRequiredService<BookingProcessor>();

        public void Dispose()
        {
            _scope.Dispose();
            ServiceProvider.Dispose();
        }
    }
}
