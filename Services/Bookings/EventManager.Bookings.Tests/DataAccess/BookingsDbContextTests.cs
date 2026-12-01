using EventManager.Bookings.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EventManager.Bookings.Api.Tests.DataAccess;

public class BookingsDbContextTests
{
    [Fact]
    public void ModelContainsOnlyOwnedTableAndColumns()
    {
        DbContextOptions<BookingsDbContext> options = new DbContextOptionsBuilder<BookingsDbContext>()
            .UseNpgsql()
            .Options;
        using BookingsDbContext context = new BookingsDbContext(options);

        ITable table = Assert.Single(context.Model.GetRelationalModel().Tables);
        Assert.Equal("bookings", table.Name);
        Assert.Empty(table.ForeignKeyConstraints);
        string[] columns = ["created_at", "event_id", "id", "processed_at", "status", "user_id"];
        Assert.Equal(columns, table.Columns.Select(column => column.Name).Order(StringComparer.Ordinal));
        Assert.Equal(typeof(string), table.FindColumn("status")!.ProviderClrType);
        Assert.False(table.FindColumn("user_id")!.IsNullable);
        Assert.False(table.FindColumn("event_id")!.IsNullable);
    }
}
