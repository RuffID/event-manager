using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Infrastructure.DataAccess.Repositories;
using EventManager.Events.Api.IntegrationTests.Infrastructure;
using EventManager.Events.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManager.Events.Api.IntegrationTests.Repositories;

/// <summary>Проверяет операции репозитория на временной базе PostgreSQL.</summary>
[Collection(PostgreSqlCollection.NAME)]
public class EventRepositoryTests(PostgresFixture database)
{
    /// <summary>Рейтинг учитывает дробную долю, разрешает равенство по Id и ограничен десятью строками.</summary>
    [Fact]
    public async Task GetTopEvents_OrdersBySoldRatioThenIdAndLimitsToTen()
    {
        // Arrange
        await database.ResetAsync();
        DateTime start = DateTime.UtcNow.Date.AddDays(10);
        DateTime end = start.AddHours(2);
        Event leader = new Event(Guid.Parse("00000000-0000-0000-0000-000000000012"), "60 of 80", null, start, end, 80);
        Event runnerUp = new Event(Guid.Parse("00000000-0000-0000-0000-000000000011"), "80 of 200", null, start, end, 200);
        Assert.True(leader.TryReserveSeats(60));
        Assert.True(runnerUp.TryReserveSeats(80));

        Event[] tied = Enumerable.Range(1, 10)
            .Select(index => new Event(Guid.Parse($"00000000-0000-0000-0000-{index:D12}"),
                $"Tied {index}", null, start, end, 10))
            .ToArray();
        await TestData.SeedAsync(database, [.. tied.Reverse(), runnerUp, leader]);
        await using EventsDbContext context = database.CreateContext();
        EventRepository repository = new EventRepository(context);

        // Act
        IReadOnlyList<Event> ranking = await repository.GetTopEventsAsync(TestContext.Current.CancellationToken);

        // Assert
        Guid[] expected = [leader.Id, runnerUp.Id, .. tied.Take(8).Select(item => item.Id)];
        Assert.Equal(expected, ranking.Select(item => item.Id));
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Add_PersistsAllFieldsOnlyAfterUnitOfWorkCommit()
    {
        // Arrange
        await database.ResetAsync();
        Event created = TestData.CreateEvent();
        Assert.True(created.TryReserveSeats(2));
        await using EventsDbContext write = database.CreateContext();
        EventRepository repository = new EventRepository(write);

        // Act
        repository.Add(created);

        // Assert
        await using (EventsDbContext beforeCommit = database.CreateContext())
        {
            Assert.False(await beforeCommit.Events.AnyAsync(CancellationToken.None));
        }

        // Act
        int savedEntries = await new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(1, savedEntries);
        await using EventsDbContext verify = database.CreateContext();

        TestData.AssertEvent(created, await verify.Events.AsNoTracking().SingleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsOnlyRequestedEventWithoutTracking()
    {
        // Arrange
        await database.ResetAsync();
        Event expected = TestData.CreateEvent("Requested");
        Event other = TestData.CreateEvent("Other");
        await TestData.SeedAsync(database, [other, expected]);
        await using EventsDbContext read = database.CreateContext();

        // Act
        Event? result = await new EventRepository(read).GetByIdAsync(expected.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        TestData.AssertEvent(expected, result);
        Assert.Empty(read.ChangeTracker.Entries());

        // Act
        result.UpdateDetails("Local change", null, result.StartAt, result.EndAt);
        int savedEntries = await new EfUnitOfWork(read).SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(0, savedEntries);
        await using EventsDbContext verify = database.CreateContext();

        TestData.AssertEvent(expected, await verify.Events.AsNoTracking().SingleAsync(item => item.Id == expected.Id, CancellationToken.None));
        TestData.AssertEvent(other, await verify.Events.AsNoTracking().SingleAsync(item => item.Id == other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullForMissingId()
    {
        // Arrange
        await database.ResetAsync();
        await TestData.SeedAsync(database, [TestData.CreateEvent()]);
        await using EventsDbContext read = database.CreateContext();

        // Act
        Event? result = await new EventRepository(read).GetByIdAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_PersistsDetailsAndSeatsWithoutChangingOtherEvent()
    {
        // Arrange
        await database.ResetAsync();
        Event expected = TestData.CreateEvent("Before");
        Event other = TestData.CreateEvent("Other");
        await TestData.SeedAsync(database, [other, expected]);
        await using EventsDbContext write = database.CreateContext();
        DateTime newStart = expected.StartAt.AddDays(1);
        DateTime newEnd = newStart.AddHours(4);

        // Act
        Event? result = await new EventRepository(write).GetByIdForUpdateAsync(expected.Id, CancellationToken.None);
        Assert.NotNull(result);
        result.UpdateDetails("After", "Changed description", newStart, newEnd);
        Assert.True(result.TryReserveSeats(3));
        await new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None);

        // Assert
        await using EventsDbContext verify = database.CreateContext();

        Event saved = await verify.Events.AsNoTracking().SingleAsync(item => item.Id == expected.Id, CancellationToken.None);
        Assert.Equal("After", saved.Title);
        Assert.Equal("Changed description", saved.Description);
        Assert.Equal(newStart, saved.StartAt);
        Assert.Equal(newEnd, saved.EndAt);
        Assert.Equal(expected.TotalSeats, saved.TotalSeats);
        Assert.Equal(expected.TotalSeats - 3, saved.AvailableSeats);
        TestData.AssertEvent(other, await verify.Events.AsNoTracking().SingleAsync(item => item.Id == other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_ReturnsNullForMissingId()
    {
        // Arrange
        await database.ResetAsync();
        await TestData.SeedAsync(database, [TestData.CreateEvent()]);
        await using EventsDbContext write = database.CreateContext();

        // Act
        Event? result = await new EventRepository(write).GetByIdForUpdateAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Empty(write.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetCurrentByIdForUpdateAsync_ReloadsTrackedEventAndRemainsUpdatable()
    {
        // Arrange
        await database.ResetAsync();
        Event expected = TestData.CreateEvent();
        Event other = TestData.CreateEvent("Other");
        await TestData.SeedAsync(database, [expected, other]);
        await using EventsDbContext write = database.CreateContext();
        Event stale = await write.Events.SingleAsync(item => item.Id == expected.Id, CancellationToken.None);
        await using (EventsDbContext external = database.CreateContext())
        {
            Event changed = await external.Events.SingleAsync(item => item.Id == expected.Id, CancellationToken.None);
            changed.UpdateDetails("External change", null, changed.StartAt, changed.EndAt);
            Assert.True(changed.TryReserveSeats(2));
            await new EfUnitOfWork(external).SaveChangesAsync(CancellationToken.None);
        }

        // Act
        Event? result = await new EventRepository(write).GetCurrentByIdForUpdateAsync(expected.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        Assert.Same(stale, result);
        Assert.Equal("External change", result.Title);
        Assert.Null(result.Description);
        Assert.Equal(expected.TotalSeats - 2, result.AvailableSeats);
        Assert.Equal(EntityState.Unchanged, write.Entry(result).State);

        // Act
        Assert.True(result.TryReserveSeats());
        await new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None);

        // Assert
        await using EventsDbContext verify = database.CreateContext();

        Event saved = await verify.Events.AsNoTracking().SingleAsync(item => item.Id == expected.Id, CancellationToken.None);
        Assert.Equal(expected.TotalSeats - 3, saved.AvailableSeats);
        Assert.Equal("External change", saved.Title);
        TestData.AssertEvent(other, await verify.Events.AsNoTracking().SingleAsync(item => item.Id == other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task GetCurrentByIdForUpdateAsync_LoadsPreviouslyUntrackedEvent()
    {
        // Arrange
        await database.ResetAsync();
        Event expected = TestData.CreateEvent();
        await TestData.SeedAsync(database, [TestData.CreateEvent("Other"), expected]);
        await using EventsDbContext read = database.CreateContext();

        // Act
        Event? result = await new EventRepository(read).GetCurrentByIdForUpdateAsync(expected.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        TestData.AssertEvent(expected, result);
        Assert.Equal(EntityState.Unchanged, read.Entry(result).State);
    }

    [Fact]
    public async Task GetCurrentByIdForUpdateAsync_ReturnsNullForMissingId()
    {
        // Arrange
        await database.ResetAsync();
        await TestData.SeedAsync(database, [TestData.CreateEvent()]);
        await using EventsDbContext read = database.CreateContext();

        // Act
        Event? result = await new EventRepository(read).GetCurrentByIdForUpdateAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetCurrentByIdForUpdateAsync_ReturnsNullForPreviouslyTrackedDeletedEvent()
    {
        // Arrange
        await database.ResetAsync();
        Event deleted = TestData.CreateEvent("Deleted");
        Event other = TestData.CreateEvent("Other");
        await TestData.SeedAsync(database, [deleted, other]);
        await using EventsDbContext read = database.CreateContext();
        await read.Events.SingleAsync(item => item.Id == deleted.Id, CancellationToken.None);
        await using (EventsDbContext external = database.CreateContext())
        {
            Event existing = await external.Events.SingleAsync(item => item.Id == deleted.Id, CancellationToken.None);
            external.Events.Remove(existing);
            await new EfUnitOfWork(external).SaveChangesAsync(CancellationToken.None);
        }

        // Act
        Event? result = await new EventRepository(read).GetCurrentByIdForUpdateAsync(deleted.Id, CancellationToken.None);

        // Assert
        Assert.Null(result);
        await using EventsDbContext verify = database.CreateContext();

        TestData.AssertEvent(other, await verify.Events.AsNoTracking().SingleAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExistsAsync_ReturnsWhetherRequestedIdExists(bool exists)
    {
        // Arrange
        await database.ResetAsync();
        Event expected = TestData.CreateEvent();
        await TestData.SeedAsync(database, [TestData.CreateEvent("Other"), expected]);
        Guid requestedId = Guid.NewGuid();
        if (exists)
        {
            requestedId = expected.Id;
        }

        await using EventsDbContext read = database.CreateContext();

        // Act
        bool result = await new EventRepository(read).ExistsAsync(requestedId, CancellationToken.None);

        // Assert
        Assert.Equal(exists, result);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Remove_KeepsUnrelatedEvent()
    {
        // Arrange
        await database.ResetAsync();
        Event deleted = TestData.CreateEvent("Deleted");
        Event other = TestData.CreateEvent("Other");
        await TestData.SeedAsync(database, [deleted, other]);
        await using EventsDbContext write = database.CreateContext();
        Event target = await write.Events.SingleAsync(item => item.Id == deleted.Id, CancellationToken.None);
        EventRepository repository = new EventRepository(write);

        // Act
        repository.Remove(target);

        // Assert
        await using (EventsDbContext beforeCommit = database.CreateContext())
        {
            Assert.True(await beforeCommit.Events.AnyAsync(item => item.Id == deleted.Id, CancellationToken.None));
        }

        // Act
        await new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None);

        // Assert
        await using EventsDbContext verify = database.CreateContext();

        TestData.AssertEvent(other, await verify.Events.AsNoTracking().SingleAsync(CancellationToken.None));
        Assert.False(await verify.Events.AnyAsync(item => item.Id == deleted.Id, CancellationToken.None));
    }
}
