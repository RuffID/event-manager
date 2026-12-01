using EventManager.Users.Application.Abstractions.Persistence;
using EventManager.Users.Domain.Exceptions;
using EventManager.Users.Infrastructure.DataAccess.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EventManager.Users.Infrastructure.DataAccess
{
    /// <summary>Сохраняет изменения общего scoped-контекста, которым владеет DI.</summary>
    /// <param name="context">Контекст текущей единицы работы.</param>
    public class EfUnitOfWork(UsersDbContext context) : IUnitOfWork
    {
        /// <inheritdoc />
        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: UserConfiguration.LOGIN_INDEX_NAME
                })
            {
                throw new UserLoginAlreadyExistsException();
            }
        }
    }
}
