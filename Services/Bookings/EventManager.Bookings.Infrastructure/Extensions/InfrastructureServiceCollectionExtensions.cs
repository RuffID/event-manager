using EventManager.Bookings.Infrastructure.DataAccess;
using EventManager.Bookings.Application.Abstractions.Persistence;
using EventManager.Bookings.Infrastructure.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EventManager.Bookings.Infrastructure.Extensions
{
    /// <summary>Подключает хранение данных и реализации прикладных портов.</summary>
    public static class InfrastructureServiceCollectionExtensions
    {
        /// <summary>Регистрирует PostgreSQL и единицу работы в текущем scope.</summary>
        /// <param name="services">Коллекция сервисов приложения.</param>
        /// <param name="configuration">Внешняя конфигурация подключения.</param>
        /// <returns>Коллекция сервисов с инфраструктурными регистрациями.</returns>
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            string? connectionString = configuration.GetConnectionString("BookingsConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Connection string 'BookingsConnection' is required.");
            }

            services.AddDbContext<BookingsDbContext>(options => options.UseNpgsql(connectionString));

            return services.AddRepositories();
        }

        /// <summary>Регистрирует репозитории и сохранение через уже зарегистрированный scoped-контекст.</summary>
        /// <param name="services">Коллекция сервисов приложения.</param>
        /// <returns>Коллекция сервисов с реализациями прикладных портов.</returns>
        public static IServiceCollection AddRepositories(this IServiceCollection services)
        {
            services.AddScoped<IBookingRepository, BookingRepository>();
            services.AddScoped<IUnitOfWork, EfUnitOfWork>();

            return services;
        }
    }
}
