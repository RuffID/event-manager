using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Infrastructure.DataAccess.Repositories;
using EventManager.Bookings.Api.IntegrationTests.Infrastructure;
using EventManager.Bookings.Domain.Entities;
using EventManager.Bookings.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace EventManager.Bookings.Api.IntegrationTests.Migrations;

[Collection(PostgreSqlCollection.NAME)]
public class ConstraintTests(PostgresFixture database)
{
    [Fact]
    public async Task BookingAdd_DuplicateIdFailsWithExactPrimaryKeyViolation()
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        Booking existing = new Booking(parentId, Guid.NewGuid());
        await TestData.SeedAsync(database, existing);
        Booking duplicate = new Booking(parentId, existing.UserId);
        await using BookingsDbContext write = database.CreateContext();

        write.Entry(duplicate).Property(item => item.Id).CurrentValue = existing.Id;

        // Act
        new BookingRepository(write).Add(duplicate);
        DbUpdateException exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => new EfUnitOfWork(write).SaveChangesAsync(CancellationToken.None));

        // Assert
        PostgresException postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("PK_bookings", postgres.ConstraintName);
        await using BookingsDbContext verify = database.CreateContext();

        TestData.AssertBooking(existing, await verify.Bookings.AsNoTracking().SingleAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("id")]
    [InlineData("event_id")]
    [InlineData("user_id")]
    [InlineData("status")]
    [InlineData("created_at")]
    public async Task Bookings_RejectNullInEveryRequiredColumn(string column)
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        Guid? id = Guid.NewGuid();
        Guid? eventId = parentId;
        Guid? userId = Guid.NewGuid();
        string? status = nameof(BookingStatus.Pending);
        DateTime? createdAt = DateTime.UtcNow;
        if (column == "id")
        {
            id = null;
        }
        else if (column == "event_id")
        {
            eventId = null;
        }
        else if (column == "user_id")
        {
            userId = null;
        }
        else if (column == "status")
        {
            status = null;
        }
        else if (column == "created_at")
        {
            createdAt = null;
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(column));
        }

        await using BookingsDbContext write = database.CreateContext();

        // Act
        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => write.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO bookings (id, event_id, user_id, status, created_at)
            VALUES ({id}, {eventId}, {userId}, {status}, {createdAt})
            """, CancellationToken.None));

        // Assert
        Assert.Equal(PostgresErrorCodes.NotNullViolation, exception.SqlState);
        Assert.Equal("bookings", exception.TableName);
        Assert.Equal(column, exception.ColumnName);
        await using BookingsDbContext verify = database.CreateContext();

        Assert.False(await verify.Bookings.AnyAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Bookings_RejectStatusLongerThanExistingColumnLimit()
    {
        // Arrange
        await database.ResetAsync();
        Guid parentId = Guid.NewGuid();
        Guid id = Guid.NewGuid();
        string status = new string('x', 21);
        DateTime createdAt = DateTime.UtcNow;
        await using BookingsDbContext write = database.CreateContext();

        // Act
        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => write.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO bookings (id, event_id, user_id, status, created_at)
            VALUES ({id}, {parentId}, {Guid.NewGuid()}, {status}, {createdAt})
            """, CancellationToken.None));

        // Assert
        Assert.Equal(PostgresErrorCodes.StringDataRightTruncation, exception.SqlState);
        await using BookingsDbContext verify = database.CreateContext();

        Assert.False(await verify.Bookings.AnyAsync(CancellationToken.None));
    }

}
