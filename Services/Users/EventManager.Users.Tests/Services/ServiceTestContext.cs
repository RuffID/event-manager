using EventManager.Users.Infrastructure.DataAccess;
using EventManager.Users.Domain.Entities;
using EventManager.Users.Application.Services;
using EventManager.Users.Application.Extensions;
using EventManager.Users.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;

namespace EventManager.Users.Api.Tests.Services
{
    internal class ServiceTestContext : IDisposable
    {
        private readonly IServiceScope _scope;

        public ServiceTestContext()
        {
            string databaseName = Guid.NewGuid().ToString();
            ServiceCollection services = new ServiceCollection();
            services.AddDbContext<UsersDbContext>(options =>
            {
                options.UseInMemoryDatabase(databaseName);
            });
            services.AddLogging();
            services.AddSecurityComponents(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "test-issuer",
                    ["Jwt:Audience"] = "test-audience",
                    ["Jwt:SigningKeyBase64"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:LifetimeMinutes"] = "15"
                })
                .Build());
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

        public UsersDbContext Context => _scope.ServiceProvider.GetRequiredService<UsersDbContext>();

        public void Dispose()
        {
            _scope.Dispose();
            ServiceProvider.Dispose();
        }
    }
}
