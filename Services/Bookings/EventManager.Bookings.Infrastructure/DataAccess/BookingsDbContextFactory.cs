using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace EventManager.Bookings.Infrastructure.DataAccess
{
    /// <summary>Создаёт контекст для EF tooling без запуска приложения и применения миграций.</summary>
    public class BookingsDbContextFactory : IDesignTimeDbContextFactory<BookingsDbContext>
    {
        /// <summary>Настраивает провайдер PostgreSQL из внешней конфигурации.</summary>
        /// <param name="args">Аргументы EF tooling; configuration-directory задаёт каталог appsettings.json.</param>
        /// <returns>Контекст для построения модели и генерации миграций.</returns>
        public BookingsDbContext CreateDbContext(string[] args)
        {
            IConfiguration arguments = new ConfigurationBuilder()
                .AddCommandLine(args)
                .Build();
            string? configurationDirectory = arguments["configuration-directory"];
            if (configurationDirectory is null)
            {
                configurationDirectory = Directory.GetCurrentDirectory();
            }

            if (string.IsNullOrWhiteSpace(configurationDirectory))
            {
                throw new ArgumentException("Configuration directory must not be empty.", nameof(args));
            }

            string configurationPath = Path.GetFullPath(configurationDirectory);
            IConfiguration configuration = new ConfigurationBuilder()
                .SetBasePath(configurationPath)
                .AddJsonFile("appsettings.json", optional: false)
                .AddEnvironmentVariables()
                .AddCommandLine(args)
                .Build();

            string? connectionString = configuration.GetConnectionString("BookingsConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Connection string 'BookingsConnection' is required.");
            }

            DbContextOptionsBuilder<BookingsDbContext> optionsBuilder = new DbContextOptionsBuilder<BookingsDbContext>();
            optionsBuilder.UseNpgsql(connectionString);

            return new BookingsDbContext(optionsBuilder.Options);
        }
    }
}
