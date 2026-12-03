using EventManager.Events.Infrastructure.DataAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EventManager.Events.Api.Tests.DataAccess;

public class EventsDbContextTests
{
    [Fact]
    public void ModelContainsOnlyOwnedTablesAndColumns()
    {
        DbContextOptions<EventsDbContext> options = new DbContextOptionsBuilder<EventsDbContext>()
            .UseNpgsql()
            .Options;
        using EventsDbContext context = new EventsDbContext(options);

        IRelationalModel model = context.Model.GetRelationalModel();
        Assert.Equal(["events", "processed_booking_confirmations"], model.Tables.Select(item => item.Name).Order());
        ITable inbox = model.FindTable("processed_booking_confirmations", null)!;
        Assert.Equal("booking_id", Assert.Single(inbox.PrimaryKey!.Columns).Name);
        ITable table = model.FindTable("events", null)!;
        Assert.Empty(table.ForeignKeyConstraints);
        string[] columns = ["available_seats", "description", "end_at", "id", "start_at", "title", "total_seats"];
        Assert.Equal(columns, table.Columns.Select(column => column.Name).Order(StringComparer.Ordinal));
        Assert.True(table.FindColumn("description")!.IsNullable);
        Assert.False(table.FindColumn("available_seats")!.IsNullable);
    }
}
