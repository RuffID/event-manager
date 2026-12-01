using EventManager.Users.Api.IntegrationTests.Infrastructure;
using EventManager.Users.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManager.Users.Api.IntegrationTests.Migrations;

[Collection(PostgreSqlCollection.NAME)]
public class MigrationTests(PostgresFixture database)
{
    [Fact]
    public async Task InitialMigrationCreatesOnlyOwnedTableAndCanBeAppliedAgain()
    {
        await database.ResetAsync();
        await using UsersDbContext context = database.CreateContext();
        CancellationToken token = TestContext.Current.CancellationToken;
        await context.Database.MigrateAsync(token);

        string applied = Assert.Single(await context.Database.GetAppliedMigrationsAsync(token));
        Assert.EndsWith("_CreateUsers", applied);
        Assert.False(context.Database.HasPendingModelChanges());
        List<string> tables = await context.Database.SqlQuery<string>(
            $"""SELECT tablename AS "Value" FROM pg_tables WHERE schemaname = current_schema() AND tablename <> '__EFMigrationsHistory'""")
            .ToListAsync(token);
        Assert.Equal("users", Assert.Single(tables));
    }
}
