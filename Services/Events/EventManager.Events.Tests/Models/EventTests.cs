using System.ComponentModel.DataAnnotations;
using Xunit;
using Event = EventManager.Events.Domain.Entities.Event;

namespace EventManager.Events.Application.Tests.Models
{
    public class EventTests
    {
        [Fact]
        public void Create_InitializesAllSeatsAsAvailable_WhenTotalSeatsIsValid()
        {
            // Arrange

            // Act
            Event @event = CreateEvent(totalSeats: 10);

            // Assert
            Assert.Equal(10, @event.TotalSeats);
            Assert.Equal(10, @event.AvailableSeats);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void Create_ThrowsValidationException_WhenTotalSeatsIsNotPositive(int totalSeats)
        {
            // Arrange

            // Act
            Action action = () => CreateEvent(totalSeats);

            // Assert
            Assert.Throws<ValidationException>(action);
        }

        [Fact]
        public void TryReserveSeats_DecreasesAvailableSeats_WhenEnoughSeatsAreAvailable()
        {
            // Arrange
            Event @event = CreateEvent(totalSeats: 5);

            // Act
            bool reserved = @event.TryReserveSeats(2);

            // Assert
            Assert.True(reserved);
            Assert.Equal(3, @event.AvailableSeats);
        }

        [Fact]
        public void TryReserveSeats_DoesNotChangeAvailableSeats_WhenSeatsAreInsufficient()
        {
            // Arrange
            Event @event = CreateEvent(totalSeats: 2);

            // Act
            bool reserved = @event.TryReserveSeats(3);

            // Assert
            Assert.False(reserved);
            Assert.Equal(2, @event.AvailableSeats);
        }

        [Fact]
        public void ReleaseSeats_IncreasesAvailableSeats_WhenSeatsWereReserved()
        {
            // Arrange
            Event @event = CreateEvent(totalSeats: 5);
            Assert.True(@event.TryReserveSeats(2));

            // Act
            @event.ReleaseSeats();

            // Assert
            Assert.Equal(4, @event.AvailableSeats);
        }

        [Fact]
        public void ReleaseSeats_ThrowsInvalidOperationException_WhenNoSeatsWereReserved()
        {
            // Arrange
            Event @event = CreateEvent(totalSeats: 5);

            // Act
            Action action = () => @event.ReleaseSeats();

            // Assert
            Assert.Throws<InvalidOperationException>(action);
            Assert.Equal(5, @event.AvailableSeats);
        }

        [Fact]
        public void Create_ThrowsValidationException_WhenStartDateIsInPast()
        {
            // Arrange
            DateTime startAt = DateTime.UtcNow.AddDays(-1);

            // Act
            Action action = () => Event.Create("Событие", null, startAt, startAt.AddHours(2), 10);

            // Assert
            Assert.Throws<ValidationException>(action);
        }

        [Fact]
        public void UpdateDetails_ThrowsValidationException_WhenStartDateIsChangedToPast()
        {
            // Arrange
            Event @event = CreateEvent(10);
            DateTime originalStartAt = @event.StartAt;
            DateTime startAt = DateTime.UtcNow.AddDays(-1);

            // Act
            Action action = () => @event.UpdateDetails("Новое название", null, startAt, startAt.AddHours(2));

            // Assert
            Assert.Throws<ValidationException>(action);
            Assert.Equal(originalStartAt, @event.StartAt);
            Assert.Equal("Тестовое событие", @event.Title);
        }

        private static Event CreateEvent(int totalSeats)
        {
            return Event.Create(
                "Тестовое событие",
                null,
                new DateTime(2030, 1, 1, 10, 0, 0),
                new DateTime(2030, 1, 1, 12, 0, 0),
                totalSeats);
        }
    }
}
