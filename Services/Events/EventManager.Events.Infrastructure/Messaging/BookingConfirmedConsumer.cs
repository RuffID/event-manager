using System.Text.Json;
using Confluent.Kafka;
using EventManager.Contracts;
using EventManager.Events.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventManager.Events.Infrastructure.Messaging;

/// <summary>Последовательно читает подтверждения и фиксирует смещение после обработки записи.</summary>
internal class BookingConfirmedConsumer(
    IOptions<KafkaOptions> options,
    IServiceScopeFactory scopes,
    ILogger<BookingConfirmedConsumer> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // В .NET 10 BackgroundService выполняет ExecuteAsync в фоновом потоке.
        ConsumerConfig config = new()
        {
            BootstrapServers = options.Value.BootstrapServers,
            GroupId = options.Value.ConsumerGroup,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false
        };
        using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(KafkaTopics.BOOKING_CONFIRMED);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string> record;
                try
                {
                    record = consumer.Consume(stoppingToken);
                }
                catch (ConsumeException exception) when (!exception.Error.IsFatal)
                {
                    logger.LogWarning(exception, "Could not read Kafka topic {Topic}.", KafkaTopics.BOOKING_CONFIRMED);
                    continue;
                }

                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                BookingConfirmed? confirmation = ReadConfirmation(record);
                if (confirmation is not null)
                {
                    BookingConfirmedHandler handler = scope.ServiceProvider.GetRequiredService<BookingConfirmedHandler>();
                    await handler.HandleAsync(confirmation, stoppingToken);
                }

                consumer.Commit(record);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Остановка хоста прерывает блокирующее ожидание записи.
        }
        finally
        {
            consumer.Close();
        }
    }

    /// <summary>Читает контракт Bookings и записывает причину пропуска испорченной записи.</summary>
    private BookingConfirmed? ReadConfirmation(ConsumeResult<string, string> record)
    {
        try
        {
            BookingConfirmed? confirmation = null;
            if (record.Message.Value is not null)
            {
                confirmation = JsonSerializer.Deserialize<BookingConfirmed>(record.Message.Value);
            }

            if (confirmation is not null && confirmation.BookingId != Guid.Empty &&
                confirmation.EventId != Guid.Empty && confirmation.Quantity > 0 &&
                record.Message.Key == confirmation.EventId.ToString("D"))
            {
                return confirmation;
            }

            logger.LogWarning("Skipping invalid booking confirmation at {Position}.", record.TopicPartitionOffset);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Skipping malformed booking confirmation at {Position}.", record.TopicPartitionOffset);
        }

        return null;
    }
}
