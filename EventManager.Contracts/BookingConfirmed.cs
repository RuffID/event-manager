namespace EventManager.Contracts
{
    /// <summary>Сообщает о подтверждении брони.</summary>
    /// <param name="BookingId">Идентификатор брони.</param>
    /// <param name="EventId">Идентификатор мероприятия.</param>
    /// <param name="UserId">Идентификатор пользователя, которому принадлежит бронь.</param>
    /// <param name="Quantity">Количество подтверждённых мест.</param>
    /// <param name="ConfirmedAt">Дата и время подтверждения в UTC.</param>
    public record BookingConfirmed(
        Guid BookingId,
        Guid EventId,
        Guid UserId,
        int Quantity,
        DateTime ConfirmedAt);
}
