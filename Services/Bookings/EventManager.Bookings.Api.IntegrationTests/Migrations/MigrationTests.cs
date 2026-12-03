using EventManager.Bookings.Api.IntegrationTests.Infrastructure;
using EventManager.Bookings.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManager.Bookings.Api.IntegrationTests.Migrations;

[Collection(PostgreSqlCollection.NAME)]
public class MigrationTests(PostgresFixture database)
{
    [Fact]
    public async Task InitialMigrationCreatesOnlyOwnedTableAndCanBeAppliedAgain()
    {
        await database.ResetAsync();
        await using BookingsDbContext context = database.CreateContext();
        CancellationToken token = TestContext.Current.CancellationToken;
        await context.Database.MigrateAsync(token);

        string applied = Assert.Single(await context.Database.GetAppliedMigrationsAsync(token));
        Assert.EndsWith("_CreateBookings", applied);
        Assert.False(context.Database.HasPendingModelChanges());
        List<string> tables = await context.Database.SqlQuery<string>(
            $"""SELECT tablename AS "Value" FROM pg_tables WHERE schemaname = current_schema() AND tablename <> '__EFMigrationsHistory'""")
            .ToListAsync(token);
        Assert.Equal("bookings", Assert.Single(tables));
    }
}
