using EventManager.Bookings.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace EventManager.Bookings.Api.Extensions
{
    /// <summary>Подключает проверку JWT и авторизацию запросов API.</summary>
    public static class AuthenticationServiceCollectionExtensions
    {
        /// <summary>Регистрирует Bearer-аутентификацию с настройками проверки JWT сервиса.</summary>
        /// <param name="services">Коллекция сервисов приложения.</param>
        /// <param name="configuration">Настройки проверки токена.</param>
        /// <returns>Коллекция сервисов с аутентификацией и авторизацией.</returns>
        public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<JwtOptions>()
                .Bind(configuration.GetRequiredSection(JwtOptions.SECTION_NAME))
                .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer) && !string.IsNullOrWhiteSpace(options.Audience),
                    "JWT issuer and audience are required.")
                .Validate(options => !string.IsNullOrWhiteSpace(options.SigningKeyBase64) &&
                    Convert.TryFromBase64String(options.SigningKeyBase64, new byte[options.SigningKeyBase64.Length], out int length) &&
                    length >= 32, "JWT signing key must contain at least 32 bytes.")
                .ValidateOnStart();

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
            services.AddAuthorization();

            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<JwtOptions>>((bearer, configured) =>
                {
                    JwtOptions jwt = configured.Value;
                    bearer.MapInboundClaims = false;
                    bearer.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwt.Issuer,
                        ValidateAudience = true,
                        ValidAudience = jwt.Audience,
                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        RequireSignedTokens = true,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(jwt.SigningKeyBase64)),
                        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                        NameClaimType = "sub",
                        RoleClaimType = "role"
                    };
                    bearer.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = context =>
                        {
                            string? subject = context.Principal?.FindFirst("sub")?.Value;
                            if (!Guid.TryParse(subject, out Guid userId) || userId == Guid.Empty)
                            {
                                context.Fail("Invalid token subject.");
                            }

                            return Task.CompletedTask;
                        }
                    };
                });

            return services;
        }
    }
}
