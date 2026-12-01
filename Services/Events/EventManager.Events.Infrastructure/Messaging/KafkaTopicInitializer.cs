using Confluent.Kafka;
using Confluent.Kafka.Admin;
using EventManager.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventManager.Events.Infrastructure.Messaging;

/// <summary>Создаёт топик подтверждений перед запуском подписчика Events.</summary>
internal class KafkaTopicInitializer(IOptions<KafkaOptions> options, ILogger<KafkaTopicInitializer> logger) : IHostedService
{
    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig
            {
                BootstrapServers = options.Value.BootstrapServers
            }).Build();
            TopicSpecification topic = new()
            {
                Name = KafkaTopics.BOOKING_CONFIRMED,
                NumPartitions = 1,
                ReplicationFactor = 1
            };
            CreateTopicsOptions createOptions = new() { RequestTimeout = TimeSpan.FromSeconds(5) };
            await admin.CreateTopicsAsync([topic], createOptions).WaitAsync(cancellationToken);
        }
        catch (CreateTopicsException exception) when (exception.Results.All(result => result.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            // Топик мог быть создан другим экземпляром Events.
        }
        catch (KafkaException exception)
        {
            logger.LogWarning(exception, "Could not create Kafka topic {Topic}.", KafkaTopics.BOOKING_CONFIRMED);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
