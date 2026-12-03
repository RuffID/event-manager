using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Domain.Entities;
using EventManager.Events.Application.Services;
using EventManager.Events.Application.Extensions;
using EventManager.Events.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;

namespace EventManager.Events.Api.Tests.Services
{
    internal class ServiceTestContext : IDisposable
    {
        private readonly IServiceScope _scope;

        public ServiceTestContext()
        {
            string databaseName = Guid.NewGuid().ToString();
            ServiceCollection services = new ServiceCollection();
            services.AddDbContext<EventsDbContext>(options =>
            {
                options.UseInMemoryDatabase(databaseName);
            });
            services.AddLogging();
            services.AddRepositories();
            services.AddApplication();

            ServiceProvider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
            _scope = ServiceProvider.CreateScope();
        }

        public ServiceProvider ServiceProvider { get; }

        public EventsDbContext Context => _scope.ServiceProvider.GetRequiredService<EventsDbContext>();

        public IEventService EventService => _scope.ServiceProvider.GetRequiredService<IEventService>();

        public async Task SeedAsync(params Event[] events)
        {
            Context.Events.AddRange(events);
            await Context.SaveChangesAsync();
            Context.ChangeTracker.Clear();
        }

        public void Dispose()
        {
            _scope.Dispose();
            ServiceProvider.Dispose();
        }
    }
}
