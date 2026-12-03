using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventManager.Events.Api.Tests.DataAccess
{
    public class RepositoryContractTests
    {
        [Theory]
        [InlineData(typeof(EventsDbContext))]
        [InlineData(typeof(IEventRepository))]
        [InlineData(typeof(IUnitOfWork))]
        public void AddRepositories_SharesDependencyOnlyWithinScope(Type serviceType)
        {
            // Arrange
            ServiceCollection services = new ServiceCollection();
            string databaseName = Guid.NewGuid().ToString();
            services.AddDbContext<EventsDbContext>(options => options.UseInMemoryDatabase(databaseName));

            // Act
            services.AddRepositories();
            using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
            using IServiceScope firstScope = provider.CreateScope();
            using IServiceScope secondScope = provider.CreateScope();

            object first = firstScope.ServiceProvider.GetRequiredService(serviceType);
            object repeated = firstScope.ServiceProvider.GetRequiredService(serviceType);
            object second = secondScope.ServiceProvider.GetRequiredService(serviceType);

            // Assert
            ServiceDescriptor descriptor = Assert.Single(services, item => item.ServiceType == serviceType);
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
            Assert.Same(first, repeated);
            Assert.NotSame(first, second);
        }

    }
}
