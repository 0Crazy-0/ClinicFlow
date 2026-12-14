using ClinicFlow.Domain.Common;

namespace ClinicFlow.Infrastructure.Persistence;

// The transaction-aware event dispatch lives in a separate partial file so the unit mutation run
// can exclude it. Deferral requires a non null CurrentTransaction and the pending notifications are
// only observable through ExecuteWithLockAsync, which requires PostgreSQL.
public sealed partial class UnitOfWork
{
    private async Task DispatchDomainEventsAsync(
        IReadOnlyList<IDomainEvent> domainEvents,
        CancellationToken cancellationToken
    )
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            foreach (var domainEvent in domainEvents)
                _pendingNotifications.Add(BuildNotification(domainEvent));
        }
        else
        {
            foreach (var domainEvent in domainEvents)
                await publisher.Publish(BuildNotification(domainEvent), cancellationToken);
        }
    }
}
