using EventManager.Bookings.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace EventManager.Bookings.Api.IntegrationTests.Infrastructure;

public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("bookings_integration_tests")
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

    public BookingsDbContext CreateContext()
    {
        DbContextOptions<BookingsDbContext> options = new DbContextOptionsBuilder<BookingsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new BookingsDbContext(options);
    }

    public async Task ResetAsync()
    {
        await DeleteDatabaseAsync();
        await using BookingsDbContext context = CreateContext();

        if (!context.Database.GetMigrations().Any())
        {
            throw new InvalidOperationException("В сборке отсутствуют миграции BookingsDbContext.");
        }

        await context.Database.MigrateAsync(CancellationToken.None);
    }

    public async Task DeleteDatabaseAsync()
    {
        await using BookingsDbContext context = CreateContext();

        await context.Database.EnsureDeletedAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }
}
