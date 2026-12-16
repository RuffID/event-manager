using EventManager.Events.Application.Abstractions.Caching;
using EventManager.Events.Application.Caching;
using EventManager.Events.Infrastructure.DataAccess;
using EventManager.Events.Application.Abstractions.Persistence;
using EventManager.Events.Infrastructure.Caching;
using EventManager.Events.Infrastructure.DataAccess.Repositories;
using EventManager.Events.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace EventManager.Events.Infrastructure.Extensions
{
    /// <summary>Подключает хранение данных и реализации прикладных портов.</summary>
    public static class InfrastructureServiceCollectionExtensions
    {
        /// <summary>Подключает PostgreSQL, Redis и обработку подтверждений брони через Kafka.</summary>
        /// <param name="services">Коллекция сервисов приложения.</param>
        /// <param name="configuration">Внешняя конфигурация подключения.</param>
        /// <returns>Коллекция сервисов с инфраструктурными регистрациями.</returns>
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            string? connectionString = configuration.GetConnectionString("EventsConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Connection string 'EventsConnection' is required.");
            }

            services.AddDbContext<EventsDbContext>(options => options.UseNpgsql(connectionString));
            services.AddRedisConnection(configuration);
            services.AddSingleton<ICache, RedisCache>();

            services.AddOptions<EventCacheOptions>()
                .Bind(configuration.GetRequiredSection(EventCacheOptions.SECTION_NAME))
                .Validate(options => options.CardTtl > TimeSpan.Zero, "EventCache:CardTtl must be positive.")
                .Validate(options => options.TopTtl > TimeSpan.Zero, "EventCache:TopTtl must be positive.")
                .ValidateOnStart();
            services.AddSingleton(provider => provider.GetRequiredService<IOptions<EventCacheOptions>>().Value);

            services.AddOptions<KafkaOptions>()
                .Bind(configuration.GetRequiredSection(KafkaOptions.SECTION_NAME))
                .Validate(options => !string.IsNullOrWhiteSpace(options.BootstrapServers), "Kafka:BootstrapServers is required.")
                .Validate(options => !string.IsNullOrWhiteSpace(options.ConsumerGroup), "Kafka:ConsumerGroup is required.")
                .ValidateOnStart();
            services.AddHostedService<KafkaTopicInitializer>();
            services.AddHostedService<BookingConfirmedConsumer>();

            return services.AddRepositories();
        }

        /// <summary>Регистрирует общий клиент Redis, который подключается при первом обращении.</summary>
        private static void AddRedisConnection(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<RedisOptions>()
                .Bind(configuration.GetRequiredSection(RedisOptions.SECTION_NAME))
                .Validate(options => !string.IsNullOrWhiteSpace(options.ConnectionString), "Redis:ConnectionString is required.")
                .ValidateOnStart();

            services.AddSingleton<IConnectionMultiplexer>(provider =>
            {
                RedisOptions settings = provider.GetRequiredService<IOptions<RedisOptions>>().Value;
                ConfigurationOptions options = ConfigurationOptions.Parse(settings.ConnectionString);
                options.AbortOnConnectFail = false;

                return ConnectionMultiplexer.Connect(options);
            });
        }

        /// <summary>Регистрирует репозитории и сохранение через уже зарегистрированный scoped-контекст.</summary>
        /// <param name="services">Коллекция сервисов приложения.</param>
        /// <returns>Коллекция сервисов с реализациями прикладных портов.</returns>
        public static IServiceCollection AddRepositories(this IServiceCollection services)
        {
            services.AddScoped<IEventRepository, EventRepository>();
            services.AddScoped<IProcessedConfirmationRepository, ProcessedConfirmationRepository>();
            services.AddScoped<IUnitOfWork, EfUnitOfWork>();

            return services;
        }
    }
}
