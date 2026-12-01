using EventManager.Users.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EventManager.Users.Infrastructure.DataAccess
{
    /// <summary>Предоставляет доступ к данным сервиса Users в базе данных.</summary>
    public class UsersDbContext : DbContext
    {
        /// <summary>Создаёт контекст с указанными параметрами подключения.</summary>
        /// <param name="options">Параметры контекста базы данных.</param>
        public UsersDbContext(DbContextOptions<UsersDbContext> options) : base(options)
        {
        }

        /// <summary>Получает набор пользователей.</summary>
        public DbSet<User> Users => Set<User>();

        /// <summary>Подключает конфигурации сущностей из сборки Infrastructure.</summary>
        /// <param name="modelBuilder">Построитель модели базы данных.</param>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(UsersDbContext).Assembly);
        }
    }
}
