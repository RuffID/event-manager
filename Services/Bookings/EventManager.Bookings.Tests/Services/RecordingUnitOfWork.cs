using EventManager.Bookings.Application.Abstractions.Persistence;

namespace EventManager.Bookings.Application.Tests.Services;

internal class RecordingUnitOfWork : IUnitOfWork
{
    public List<CancellationToken> SavedTokens { get; } = [];
    public Exception? SaveError { get; set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        SavedTokens.Add(cancellationToken);
        if (SaveError is not null)
        {
            return Task.FromException<int>(SaveError);
        }

        return Task.FromResult(1);
    }
}
