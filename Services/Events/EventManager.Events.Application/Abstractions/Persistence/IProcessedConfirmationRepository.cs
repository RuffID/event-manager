namespace EventManager.Events.Application.Abstractions.Persistence;

/// <summary>Хранит отметки об обработанных подтверждениях в базе Events.</summary>
public interface IProcessedConfirmationRepository
{
    /// <summary>Проверяет, было ли подтверждение этой брони уже обработано.</summary>
    Task<bool> ExistsAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>Добавляет отметку в текущую единицу работы.</summary>
    void Add(Guid bookingId);
}
