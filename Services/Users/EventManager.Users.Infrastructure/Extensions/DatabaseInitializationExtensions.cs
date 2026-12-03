using EventManager.Users.Infrastructure.DataAccess;
using EventManager.Users.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventManager.Users.Infrastructure.Extensions
{
    /// <summary>Содержит инфраструктурную инициализацию хранилища при запуске.</summary>
    public static class DatabaseInitializationExtensions
    {
        /// <summary>Применяет миграции и создаёт настроенную учётную запись администратора.</summary>
        /// <param name="services">Корневой поставщик сервисов построенного приложения.</param>
        public static async Task InitializeDatabaseAsync(this IServiceProvider services)
        {
            await using AsyncServiceScope scope = services.CreateAsyncScope();
            UsersDbContext db = scope.ServiceProvider.GetRequiredService<UsersDbContext>();
            BootstrapAdmin bootstrapAdmin = scope.ServiceProvider.GetRequiredService<BootstrapAdmin>();

            await db.Database.MigrateAsync();
            await bootstrapAdmin.InitializeAsync();
        }
    }
}
