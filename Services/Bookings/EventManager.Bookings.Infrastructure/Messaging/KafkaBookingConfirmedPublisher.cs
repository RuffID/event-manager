using System.Text.Json;
using Confluent.Kafka;
using EventManager.Bookings.Application.Abstractions.Messaging;
using EventManager.Contracts;
using Microsoft.Extensions.Options;

namespace EventManager.Bookings.Infrastructure.Messaging;

/// <summary>Отправляет подтверждения брони в Kafka через общий продюсер.</summary>
internal sealed class KafkaBookingConfirmedPublisher : IBookingConfirmedPublisher, IDisposable
{
    private readonly IProducer<string, string> _producer;

    /// <summary>Создаёт продюсер для настроенного брокера.</summary>
    public KafkaBookingConfirmedPublisher(IOptions<KafkaOptions> options)
    {
        ProducerConfig config = new()
        {
            BootstrapServers = options.Value.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true
        };
        _producer = new ProducerBuilder<string, string>(config).Build();
    }

    /// <inheritdoc />
    public async Task PublishAsync(BookingConfirmed confirmation, CancellationToken cancellationToken)
    {
        Message<string, string> message = new()
        {
            Key = confirmation.EventId.ToString("D"),
            Value = JsonSerializer.Serialize(confirmation)
        };

        await _producer.ProduceAsync(KafkaTopics.BOOKING_CONFIRMED, message, cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _producer.Dispose();
    }
}
