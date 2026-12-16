using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Caching;
using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Domain.Entities;
using EventManager.Events.Application.Services;
using EventManager.Events.Application.Extensions;
using EventManager.Events.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace EventManager.Events.Api.Tests.Services
{
    /// <summary>Готовит сервисы с базой в памяти и заглушкой кеша.</summary>
    internal class ServiceTestContext : IDisposable
    {
        private readonly IServiceScope _scope;

        /// <summary>Создаёт изолированный набор зависимостей для теста.</summary>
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
            services.AddSingleton(Mock.Of<ICache>());
            services.AddSingleton(new EventCacheOptions
            {
                CardTtl = TimeSpan.FromSeconds(15),
                TopTtl = TimeSpan.FromSeconds(45)
            });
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
