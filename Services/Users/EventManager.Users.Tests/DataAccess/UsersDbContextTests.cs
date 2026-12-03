using EventManager.Users.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EventManager.Users.Api.Tests.DataAccess;

public class UsersDbContextTests
{
    [Fact]
    public void ModelContainsOnlyOwnedTableAndColumns()
    {
        DbContextOptions<UsersDbContext> options = new DbContextOptionsBuilder<UsersDbContext>()
            .UseNpgsql()
            .Options;
        using UsersDbContext context = new UsersDbContext(options);

        ITable table = Assert.Single(context.Model.GetRelationalModel().Tables);
        Assert.Equal("users", table.Name);
        Assert.Empty(table.ForeignKeyConstraints);
        string[] columns = ["id", "login", "password_hash", "role"];
        Assert.Equal(columns, table.Columns.Select(column => column.Name).Order(StringComparer.Ordinal));
        Assert.Contains(table.Indexes, index => index.IsUnique && index.Columns.Single().Name == "login");
    }
}
