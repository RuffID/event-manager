using EventManager.Events.Api.IntegrationTests.Infrastructure;
using EventManager.Events.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManager.Events.Api.IntegrationTests.Migrations;

[Collection(PostgreSqlCollection.NAME)]
public class MigrationTests(PostgresFixture database)
{
    [Fact]
    public async Task MigrationsCreateOnlyOwnedTablesAndCanBeAppliedAgain()
    {
        await database.ResetAsync();
        await using EventsDbContext context = database.CreateContext();
        CancellationToken token = TestContext.Current.CancellationToken;
        await context.Database.MigrateAsync(token);

        Assert.Collection(await context.Database.GetAppliedMigrationsAsync(token),
            migration => Assert.EndsWith("_CreateEvents", migration),
            migration => Assert.EndsWith("_AddProcessedBookingConfirmations", migration));
        Assert.False(context.Database.HasPendingModelChanges());
        List<string> tables = await context.Database.SqlQuery<string>(
            $"""SELECT tablename AS "Value" FROM pg_tables WHERE schemaname = current_schema() AND tablename <> '__EFMigrationsHistory'""")
            .ToListAsync(token);
        Assert.Equal(["events", "processed_booking_confirmations"], tables.Order());
    }
}
