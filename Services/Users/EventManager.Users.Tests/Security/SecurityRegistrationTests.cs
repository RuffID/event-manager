using EventManager.Users.Application.Abstractions.Security;
using EventManager.Users.Infrastructure.Extensions;
using EventManager.Users.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventManager.Users.Api.Tests.Security
{
    /// <summary>
    /// Проверяет регистрацию сервисов безопасности и валидацию настроек JWT при запуске.
    /// </summary>
    public class SecurityRegistrationTests
    {
        /// <summary>
        /// Проверяет, что при корректных настройках доступны хеширование паролей и выпуск JWT.
        /// </summary>
        [Fact]
        public async Task AddSecurityComponents_ResolvesComponents_WhenSettingsAreValid()
        {
            // Arrange
            Dictionary<string, string?> values = CreateSettings();

            using ServiceProvider provider = CreateProvider(values);
            using IServiceScope scope = provider.CreateScope();

            IAsyncStartupValidator validator = provider.GetRequiredService<IAsyncStartupValidator>();

            // Act
            await validator.ValidateAsync(TestContext.Current.CancellationToken);

            IPasswordHasher hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            IJwtTokenGenerator generator = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
            JwtOptions options = provider.GetRequiredService<IOptions<JwtOptions>>().Value;

            // Assert
            Assert.IsType<PasswordHashingService>(hasher);
            Assert.IsType<JwtTokenGenerator>(generator);
            Assert.Equal(values["Jwt:Issuer"], options.Issuer);
            Assert.Equal(values["Jwt:Audience"], options.Audience);
            Assert.Equal(values["Jwt:SigningKeyBase64"], options.SigningKeyBase64);
            Assert.Equal(15, options.LifetimeMinutes);
        }

        /// <summary>
        /// Проверяет, что при запуске валидатор отклоняет некорректные настройки JWT.
        /// </summary>
        [Theory]
        [InlineData("Jwt:Issuer", "")]
        [InlineData("Jwt:Audience", " ")]
        [InlineData("Jwt:SigningKeyBase64", "")]
        [InlineData("Jwt:SigningKeyBase64", "invalid-base64")]
        [InlineData("Jwt:SigningKeyBase64", "c2hvcnQ=")]
        [InlineData("Jwt:LifetimeMinutes", "0")]
        [InlineData("Jwt:LifetimeMinutes", "-1")]
        public async Task AddSecurityComponents_RejectsInvalidSettings_DuringStartupValidation(string key, string value)
        {
            // Arrange
            Dictionary<string, string?> values = CreateSettings();
            values[key] = value;

            using ServiceProvider provider = CreateProvider(values);

            IAsyncStartupValidator validator = provider.GetRequiredService<IAsyncStartupValidator>();

            // Act
            Func<Task> action = () => validator.ValidateAsync(TestContext.Current.CancellationToken);

            // Assert
            await Assert.ThrowsAsync<OptionsValidationException>(action);
        }

        private static Dictionary<string, string?> CreateSettings()
        {
            return new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "test-issuer",
                ["Jwt:Audience"] = "test-api",
                ["Jwt:SigningKeyBase64"] = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=",
                ["Jwt:LifetimeMinutes"] = "15"
            };
        }

        private static ServiceProvider CreateProvider(Dictionary<string, string?> values)
        {
            IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            ServiceCollection services = new ServiceCollection();
            services.AddSecurityComponents(configuration);

            return services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
        }
    }
}
