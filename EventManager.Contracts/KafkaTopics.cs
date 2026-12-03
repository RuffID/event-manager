namespace EventManager.Contracts
{
    /// <summary>Содержит имена топиков, общие для сервисов.</summary>
    public static class KafkaTopics
    {
        /// <summary>Топик для сообщений о подтверждении брони.</summary>
        public const string BOOKING_CONFIRMED = "booking-confirmed";
    }
}
