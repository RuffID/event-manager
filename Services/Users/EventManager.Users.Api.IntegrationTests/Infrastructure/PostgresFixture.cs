using EventManager.Users.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace EventManager.Users.Api.IntegrationTests.Infrastructure;

public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("users_integration_tests")
        .WithUsername("integration_user")
        .WithPassword("integration_password")
        .Build();

    public async ValueTask InitializeAsync()
    {
        try
        {
            await _postgres.StartAsync();
        }
        catch
        {
            await _postgres.DisposeAsync();
            throw;
        }
    }

    public UsersDbContext CreateContext()
    {
        DbContextOptions<UsersDbContext> options = new DbContextOptionsBuilder<UsersDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new UsersDbContext(options);
    }

    public async Task ResetAsync()
    {
        await DeleteDatabaseAsync();
        await using UsersDbContext context = CreateContext();

        if (!context.Database.GetMigrations().Any())
        {
            throw new InvalidOperationException("В сборке отсутствуют миграции UsersDbContext.");
        }

        await context.Database.MigrateAsync(CancellationToken.None);
    }

    public async Task DeleteDatabaseAsync()
    {
        await using UsersDbContext context = CreateContext();

        await context.Database.EnsureDeletedAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }
}
