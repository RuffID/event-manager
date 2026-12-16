namespace EventManager.Events.Infrastructure.Caching;

/// <summary>Настройки подключения сервиса Events к Redis.</summary>
internal class RedisOptions
{
    public const string SECTION_NAME = "Redis";

    public string ConnectionString { get; set; } = string.Empty;
}
