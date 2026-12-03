namespace EventManager.Bookings.Infrastructure.Messaging;

/// <summary>Настройки подключения Bookings к Kafka.</summary>
internal sealed class KafkaOptions
{
    public const string SECTION_NAME = "Kafka";

    public string BootstrapServers { get; set; } = string.Empty;
}
