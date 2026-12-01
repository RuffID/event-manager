using EventManager.Users.Api.IntegrationTests.Infrastructure;
using EventManager.Users.Domain.Entities;
using EventManager.Users.Domain.Enums;
using EventManager.Users.Domain.Exceptions;
using EventManager.Users.Infrastructure.DataAccess;
using EventManager.Users.Infrastructure.DataAccess.Repositories;
using EventManager.Users.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace EventManager.Users.Api.IntegrationTests.Repositories;

[Collection(PostgreSqlCollection.NAME)]
public class UserRepositoryTests(PostgresFixture database)
{
    [Theory]
    [InlineData(UserRole.User)]
    [InlineData(UserRole.Admin)]
    public async Task Add_StoresUserOnlyAfterCommitAndFindsByLoginWithoutTracking(UserRole role)
    {
        // Arrange
        await database.ResetAsync();
        PasswordHashingService hasher = new PasswordHashingService();
        string passwordHash = hasher.Hash("private-password");
        User user = new User(Guid.NewGuid(), "learner", passwordHash, role);
        await using UsersDbContext write = database.CreateContext();
        UserRepository repository = new UserRepository(write);

        // Act
        repository.Add(user);

        // Assert
        await using (UsersDbContext before = database.CreateContext())
        {
            Assert.False(await before.Users.AnyAsync(TestContext.Current.CancellationToken));
        }

        // Act
        int saved = await new EfUnitOfWork(write).SaveChangesAsync(TestContext.Current.CancellationToken);
        await using UsersDbContext read = database.CreateContext();
        User? found = await new UserRepository(read).GetByLoginAsync(user.Login, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, saved);
        Assert.NotNull(found);
        Assert.Equal(user.Id, found.Id);
        Assert.Equal(user.Login, found.Login);
        Assert.Equal(role, found.Role);
        Assert.Equal(passwordHash, found.PasswordHash);
        Assert.NotEqual("private-password", found.PasswordHash);
        Assert.True(hasher.Verify("private-password", found.PasswordHash));
        Assert.Empty(read.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetByLogin_ReturnsNullForUnknownLogin()
    {
        // Arrange
        await database.ResetAsync();
        await using UsersDbContext context = database.CreateContext();
        User existing = TestData.CreateUser();
        UserRepository repository = new UserRepository(context);
        repository.Add(existing);
        await new EfUnitOfWork(context).SaveChangesAsync(TestContext.Current.CancellationToken);
        context.ChangeTracker.Clear();

        // Act
        User? missing = await repository.GetByLoginAsync("missing-login", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(missing);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Single(await context.Users.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task UniqueLogin_RejectsSecondInsertEvenWhenBothPrechecksPassed()
    {
        // Arrange
        await database.ResetAsync();
        await using UsersDbContext first = database.CreateContext();
        await using UsersDbContext second = database.CreateContext();
        UserRepository firstRepository = new UserRepository(first);
        UserRepository secondRepository = new UserRepository(second);
        const string LOGIN = "same-login";
        Assert.Null(await firstRepository.GetByLoginAsync(LOGIN, TestContext.Current.CancellationToken));
        Assert.Null(await secondRepository.GetByLoginAsync(LOGIN, TestContext.Current.CancellationToken));
        User expected = new User(Guid.NewGuid(), LOGIN, "first-hash");
        firstRepository.Add(expected);
        secondRepository.Add(new User(Guid.NewGuid(), LOGIN, "second-hash"));
        await new EfUnitOfWork(first).SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        Func<Task> action = () => new EfUnitOfWork(second).SaveChangesAsync(TestContext.Current.CancellationToken);

        // Assert
        await Assert.ThrowsAsync<UserLoginAlreadyExistsException>(action);
        await using UsersDbContext verify = database.CreateContext();

        User stored = Assert.Single(await verify.Users.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(expected.Id, stored.Id);
        Assert.Equal(expected.PasswordHash, stored.PasswordHash);
    }

}
