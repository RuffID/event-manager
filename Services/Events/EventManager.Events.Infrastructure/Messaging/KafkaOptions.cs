namespace EventManager.Events.Infrastructure.Messaging;

/// <summary>Настройки подключения подписчика Events к Kafka.</summary>
internal class KafkaOptions
{
    public const string SECTION_NAME = "Kafka";

    public string BootstrapServers { get; set; } = string.Empty;

    public string ConsumerGroup { get; set; } = string.Empty;
}
