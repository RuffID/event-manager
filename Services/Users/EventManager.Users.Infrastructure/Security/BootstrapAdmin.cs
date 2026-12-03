using EventManager.Users.Application.Abstractions.Persistence;
using EventManager.Users.Application.Abstractions.Security;
using EventManager.Users.Domain.Entities;
using EventManager.Users.Domain.Enums;
using EventManager.Users.Domain.Exceptions;
using Microsoft.Extensions.Options;

namespace EventManager.Users.Infrastructure.Security;

/// <summary>Создаёт администратора по настройкам запуска Users.</summary>
public class BootstrapAdmin(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IOptions<BootstrapAdminOptions> options)
{
    private readonly BootstrapAdminOptions _configuration = options.Value;

    /// <summary>Создаёт администратора при свободном логине и проверяет роль существующей учётной записи.</summary>
    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_configuration.Login))
        {
            return;
        }

        string login = _configuration.Login.Trim();
        User? existing = await users.GetByLoginAsync(login, CancellationToken.None);
        if (existing is null)
        {
            string passwordHash = passwordHasher.Hash(_configuration.Password);
            users.Add(new User(Guid.NewGuid(), login, passwordHash, UserRole.Admin));

            try
            {
                await unitOfWork.SaveChangesAsync(CancellationToken.None);
                return;
            }
            catch (UserLoginAlreadyExistsException)
            {
                existing = await users.GetByLoginAsync(login, CancellationToken.None);
                if (existing is null)
                {
                    throw;
                }
            }
        }

        if (existing.Role != UserRole.Admin)
        {
            throw new InvalidOperationException("The configured bootstrap login belongs to a non-admin account.");
        }
    }
}
