using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Infrastructure.DataAccess.Repositories;
using EventManager.Bookings.Api.IntegrationTests.Infrastructure;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManager.Bookings.Api.IntegrationTests.Repositories;

[Collection(PostgreSqlCollection.NAME)]
public class BookingRepositoryTests(PostgresFixture database)
{
    [Fact]
    public async Task Add_PersistsBookingOnlyAfterCommit()
    {
        // Arrange
        await database.ResetAsync();
        Guid createdEventId = Guid.NewGuid();
        Booking createdBooking = new Booking(createdEventId, Guid.NewGuid());
        await using BookingsDbContext write = database.CreateContext();
        BookingRepository bookings = new BookingRepository(write);

        // Act
        bookings.Add(createdBooking);

        // Assert
        await using (BookingsDbContext beforeCommit = database.CreateContext())
        {
            Assert.False(await beforeCommit.Bookings.AnyAsync(CancellationToken.None));
        }

        // Act
        int savedEntries = await new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(1, savedEntries);
        await using BookingsDbContext verify = database.CreateContext();

        TestData.AssertBooking(createdBooking, await verify.Bookings.AsNoTracking().SingleAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(BookingStatus.Pending)]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Rejected)]
    public async Task GetByIdAsync_ReturnsOnlyRequestedBookingWithoutTracking(BookingStatus status)
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        Guid otherEventId = Guid.NewGuid();
        Booking expected = new Booking(parentId, Guid.NewGuid());
        CompleteBooking(expected, status);
        Booking sibling = new Booking(parentId, Guid.NewGuid());
        Booking unrelated = new Booking(otherEventId, Guid.NewGuid());
        await TestData.SeedAsync(database, unrelated, sibling, expected);
        await using BookingsDbContext read = database.CreateContext();

        // Act
        Booking? result = await new BookingRepository(read).GetByIdAsync(expected.Id, CancellationToken.None);

        // Assert
        Assert.NotNull(result);
        TestData.AssertBooking(expected, result);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetByIdAsync_DoesNotPersistLocalStatusChange()
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        Booking expected = new Booking(parentId, Guid.NewGuid());
        await TestData.SeedAsync(database, expected);
        await using BookingsDbContext read = database.CreateContext();

        // Act
        Booking? result = await new BookingRepository(read).GetByIdAsync(expected.Id, CancellationToken.None);
        Assert.NotNull(result);
        result.Confirm();
        int savedEntries = await new EfUnitOfWork(read).SaveChangesAsync(CancellationToken.None);

        // Assert
        Assert.Equal(0, savedEntries);
        await using BookingsDbContext verify = database.CreateContext();

        TestData.AssertBooking(expected, await verify.Bookings.AsNoTracking().SingleAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullForMissingId()
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        await TestData.SeedAsync(database, new Booking(parentId, Guid.NewGuid()));
        await using BookingsDbContext read = database.CreateContext();

        // Act
        Booking? result = await new BookingRepository(read).GetByIdAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.Null(result);
    }

    [Theory]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Rejected)]
    public async Task GetByIdForUpdateAsync_PersistsStatusAndProcessingTimeAndKeepsOtherRows(BookingStatus status)
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        Booking expected = new Booking(parentId, Guid.NewGuid());
        Booking other = new Booking(parentId, Guid.NewGuid());
        await TestData.SeedAsync(database, other, expected);
        await using BookingsDbContext write = database.CreateContext();

        // Act
        Booking? result = await new BookingRepository(write).GetByIdForUpdateAsync(expected.Id, CancellationToken.None);
        Assert.NotNull(result);
        CompleteBooking(result, status);
        await new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None);

        // Assert
        await using BookingsDbContext verify = database.CreateContext();

        Booking saved = await verify.Bookings.AsNoTracking().SingleAsync(item => item.Id == expected.Id, CancellationToken.None);
        TestData.AssertBooking(result, saved);
        Assert.Equal(status, saved.Status);
        Assert.NotNull(saved.ProcessedAt);
        TestData.AssertBooking(other, await verify.Bookings.AsNoTracking().SingleAsync(item => item.Id == other.Id, CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_ReturnsNullForMissingId()
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        await TestData.SeedAsync(database, new Booking(parentId, Guid.NewGuid()));
        await using BookingsDbContext write = database.CreateContext();

        // Act
        Booking? result = await new BookingRepository(write).GetByIdForUpdateAsync(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Assert.Null(result);
        Assert.Empty(write.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetPendingIdsAsync_ReturnsOnlyMaterializedPendingIdsAcrossEvents()
    {
        // Arrange
        await database.ResetAsync();
        Guid firstEventId = Guid.NewGuid();
        Guid secondEventId = Guid.NewGuid();
        Booking first = new Booking(firstEventId, Guid.NewGuid());
        Booking second = new Booking(secondEventId, Guid.NewGuid());
        Booking confirmed = new Booking(firstEventId, Guid.NewGuid());
        Booking rejected = new Booking(secondEventId, Guid.NewGuid());
        confirmed.Confirm();
        rejected.Reject();
        await TestData.SeedAsync(database, confirmed, first, rejected, second);
        IReadOnlyList<Guid> result;
        int trackedEntries;

        // Act
        await using (BookingsDbContext read = database.CreateContext())
        {
            result = await new BookingRepository(read).GetPendingIdsAsync(CancellationToken.None);
            trackedEntries = read.ChangeTracker.Entries().Count();
        }

        // Assert
        // Порядок Pending не входит в контракт; проверяется точный состав после освобождения контекста.
        Assert.Equal(0, trackedEntries);
        Assert.Equal(2, result.Count);
        Assert.Contains(first.Id, result);
        Assert.Contains(second.Id, result);
        Assert.DoesNotContain(confirmed.Id, result);
        Assert.DoesNotContain(rejected.Id, result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetPendingIdsAsync_ReturnsEmptyWhenNoPendingBookings(bool seedCompleted)
    {
        // Arrange
        await database.ResetAsync();
        if (seedCompleted)
        {
            Guid parentId = Guid.NewGuid();
            Booking confirmed = new Booking(parentId, Guid.NewGuid());
            Booking rejected = new Booking(parentId, Guid.NewGuid());
            confirmed.Confirm();
            rejected.Reject();
            await TestData.SeedAsync(database, confirmed, rejected);
        }

        await using BookingsDbContext read = database.CreateContext();

        // Act
        IReadOnlyList<Guid> result = await new BookingRepository(read).GetPendingIdsAsync(CancellationToken.None);

        // Assert
        Assert.Empty(result);
        Assert.Empty(read.ChangeTracker.Entries());
    }

    private static void CompleteBooking(Booking booking, BookingStatus status)
    {
        if (status == BookingStatus.Confirmed)
        {
            booking.Confirm();
        }
        else if (status == BookingStatus.Rejected)
        {
            booking.Reject();
        }
        else if (status != BookingStatus.Pending)
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }
    }
}
