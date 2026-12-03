using EventManager.Events.Api.Swagger;
using EventManager.Events.Application.Models.Dtos;
using Microsoft.OpenApi;
using System.Reflection;

namespace EventManager.Events.Api.Extensions
{
    /// <summary>
    /// Содержит методы расширения для регистрации Presentation.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>Регистрирует контроллеры, Swagger и XML-документацию API и прикладных DTO.</summary>
        /// <param name="services">Коллекция сервисов приложения.</param>
        /// <returns>Коллекция сервисов с регистрациями Presentation.</returns>
        public static IServiceCollection AddPresentation(this IServiceCollection services)
        {
            services.AddControllers();

            // Регистрирует Swagger и подключает XML-документацию API и Application.
            services.AddSwaggerGen(options =>
            {
                string apiXmlFileName = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
                string applicationXmlFileName = $"{typeof(EventDto).Assembly.GetName().Name}.xml";

                options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, apiXmlFileName));
                options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, applicationXmlFileName));
                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Вставьте JWT из ответа POST /auth/login без префикса Bearer."
                });
                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                });
                options.OperationFilter<AuthorizationOperationFilter>();
            });

            return services;
        }
    }
}
