using EventManager.Users.Infrastructure.DataAccess;
using EventManager.Users.Domain.Entities;
using Xunit;

namespace EventManager.Users.Api.IntegrationTests.Infrastructure;

public static class TestData
{
    public static User CreateUser(Guid? id = null)
    {
        Guid userId = id ?? Guid.NewGuid();

        return new User(userId, $"user-{userId:N}", "test-hash");
    }

}
