using EventManager.Bookings.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EventManager.Bookings.Infrastructure.DataAccess
{
    /// <summary>Предоставляет доступ к данным сервиса Bookings в базе данных.</summary>
    public class BookingsDbContext : DbContext
    {
        /// <summary>Создаёт контекст с указанными параметрами подключения.</summary>
        /// <param name="options">Параметры контекста базы данных.</param>
        public BookingsDbContext(DbContextOptions<BookingsDbContext> options) : base(options)
        {
        }

        /// <summary>Получает набор бронирований.</summary>
        public DbSet<Booking> Bookings => Set<Booking>();

        /// <summary>Подключает конфигурации сущностей из сборки Infrastructure.</summary>
        /// <param name="modelBuilder">Построитель модели базы данных.</param>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingsDbContext).Assembly);
        }
    }
}
