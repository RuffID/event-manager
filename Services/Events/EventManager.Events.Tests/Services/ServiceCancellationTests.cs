using EventManager.Events.Domain.Entities;
using EventManager.Events.Application.Models.Dtos;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManager.Events.Api.Tests.Services
{
    /// <summary>Проверяет отмену операций сервиса мероприятий.</summary>
    public class ServiceCancellationTests
    {
        /// <summary>Заранее отменённый запрос не меняет данные.</summary>
        [Theory]
        [InlineData("list")]
        [InlineData("top")]
        [InlineData("get-event")]
        [InlineData("create-event")]
        [InlineData("update-event")]
        [InlineData("delete-event")]
        public async Task Service_StopsWithoutChangingData_WhenTokenIsCancelled(string operation)
        {
            // Arrange
            using ServiceTestContext database = new ServiceTestContext();
            DateTime startAt = DateTime.UtcNow.AddDays(1);
            Event existing = Event.Create("Исходное событие", null, startAt, startAt.AddHours(2), 2);
            await database.SeedAsync(existing);
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            CancellationToken token = cancellation.Token;
            CreateEventDto create = new CreateEventDto
            {
                Title = "Новое событие",
                StartAt = startAt,
                EndAt = startAt.AddHours(2),
                TotalSeats = 2
            };
            UpdateEventDto update = new UpdateEventDto
            {
                Title = "Новое название",
                StartAt = startAt,
                EndAt = startAt.AddHours(2)
            };

            // Act
            Task action = operation switch
            {
                "list" => database.EventService.GetEventsAsync(cancellationToken: token),
                "top" => database.EventService.GetTopEventsAsync(token),
                "get-event" => database.EventService.GetEventByIdAsync(existing.Id, token),
                "create-event" => database.EventService.CreateEventAsync(create, token),
                "update-event" => database.EventService.UpdateEventAsync(existing.Id, update, token),
                "delete-event" => database.EventService.DeleteEventAsync(existing.Id, token),
                _ => throw new ArgumentOutOfRangeException(nameof(operation))
            };

            // Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => action);
            database.Context.ChangeTracker.Clear();
            Event stored = await database.Context.Events.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal("Исходное событие", stored.Title);
            Assert.Equal(2, stored.AvailableSeats);
        }

    }
}
