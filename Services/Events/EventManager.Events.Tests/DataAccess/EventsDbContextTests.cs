using EventManager.Events.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EventManager.Events.Api.Tests.DataAccess;

public class EventsDbContextTests
{
    [Fact]
    public void ModelContainsOnlyOwnedTableAndColumns()
    {
        DbContextOptions<EventsDbContext> options = new DbContextOptionsBuilder<EventsDbContext>()
            .UseNpgsql()
            .Options;
        using EventsDbContext context = new EventsDbContext(options);

        ITable table = Assert.Single(context.Model.GetRelationalModel().Tables);
        Assert.Equal("events", table.Name);
        Assert.Empty(table.ForeignKeyConstraints);
        string[] columns = ["available_seats", "description", "end_at", "id", "start_at", "title", "total_seats"];
        Assert.Equal(columns, table.Columns.Select(column => column.Name).Order(StringComparer.Ordinal));
        Assert.True(table.FindColumn("description")!.IsNullable);
        Assert.False(table.FindColumn("available_seats")!.IsNullable);
    }
}
