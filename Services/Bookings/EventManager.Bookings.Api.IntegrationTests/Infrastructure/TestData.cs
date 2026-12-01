using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Domain.Entities;
using Xunit;

namespace EventManager.Bookings.Api.IntegrationTests.Infrastructure;

public static class TestData
{
    public static async Task SeedAsync(PostgresFixture database, params Booking[] bookings)
    {
        await using BookingsDbContext context = database.CreateContext();

        context.Bookings.AddRange(bookings);
        await new EfUnitOfWork(context).SaveChangesAsync(CancellationToken.None);
    }

    public static void AssertBooking(Booking expected, Booking actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.EventId, actual.EventId);
        Assert.Equal(expected.UserId, actual.UserId);
        Assert.Equal(expected.Status, actual.Status);
        AssertTime(expected.CreatedAt, actual.CreatedAt);
        if (expected.ProcessedAt.HasValue)
        {
            Assert.NotNull(actual.ProcessedAt);
            AssertTime(expected.ProcessedAt.Value, actual.ProcessedAt.Value);
        }
        else
        {
            Assert.Null(actual.ProcessedAt);
        }
    }

    private static void AssertTime(DateTime expected, DateTime actual)
    {
        // PostgreSQL и .NET могут хранить время с разной точностью.
        Assert.InRange(actual, expected.AddMilliseconds(-1), expected.AddMilliseconds(1));
        Assert.Equal(DateTimeKind.Utc, actual.Kind);
    }
}
