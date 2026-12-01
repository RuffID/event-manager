using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Domain.Entities;
using Xunit;

namespace EventManager.Events.Api.IntegrationTests.Infrastructure;

public static class TestData
{
    public static Event CreateEvent(string title = "Test event", DateTime? startAt = null,
        DateTime? endAt = null, string? description = "Description", int seats = 10)
    {
        DateTime start = DateTime.UtcNow.Date.AddDays(10);
        if (startAt.HasValue)
        {
            start = startAt.Value;
        }

        DateTime end = start.AddHours(2);
        if (endAt.HasValue)
        {
            end = endAt.Value;
        }

        return Event.Create(title, description, start, end, seats);
    }

    public static async Task SeedAsync(PostgresFixture database, Event[] events)
    {
        await using EventsDbContext context = database.CreateContext();

        context.Events.AddRange(events);
        await new EfUnitOfWork(context).SaveChangesAsync(CancellationToken.None);
    }

    public static void AssertEvent(Event expected, Event actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Title, actual.Title);
        Assert.Equal(expected.Description, actual.Description);
        Assert.Equal(expected.StartAt, actual.StartAt);
        Assert.Equal(expected.EndAt, actual.EndAt);
        Assert.Equal(expected.TotalSeats, actual.TotalSeats);
        Assert.Equal(expected.AvailableSeats, actual.AvailableSeats);
    }

}
