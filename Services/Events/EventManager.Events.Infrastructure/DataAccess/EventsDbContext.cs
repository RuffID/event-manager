using EventManager.Events.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EventManager.Events.Infrastructure.DataAccess
{
    /// <summary>Предоставляет доступ к данным сервиса Events в базе данных.</summary>
    public class EventsDbContext : DbContext
    {
        /// <summary>Создаёт контекст с указанными параметрами подключения.</summary>
        /// <param name="options">Параметры контекста базы данных.</param>
        public EventsDbContext(DbContextOptions<EventsDbContext> options) : base(options)
        {
        }

        /// <summary>Получает набор событий.</summary>
        public DbSet<Event> Events => Set<Event>();

        /// <summary>Подключает конфигурации сущностей из сборки Infrastructure.</summary>
        /// <param name="modelBuilder">Построитель модели базы данных.</param>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(EventsDbContext).Assembly);
        }
    }
}
