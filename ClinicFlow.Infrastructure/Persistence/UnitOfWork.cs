using ClinicFlow.Application.Common.Models;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Interfaces;
using MediatR;

namespace ClinicFlow.Infrastructure.Persistence;

/// <summary>
/// Orchestrates the transaction boundary and publishes captured domain events.
/// </summary>
/// <remarks>
/// Events are captured and cleared before persistence to prevent re publication on retry.
/// If an explicit transaction is active, publication is deferred until the transaction commits,
/// ensuring consistency between persisted state and side effects.
/// Otherwise, events are published immediately after <see cref="SaveChangesAsync"/> completes.
/// </remarks>
public sealed partial class UnitOfWork(ApplicationDbContext dbContext, IPublisher publisher)
    : IUnitOfWork
{
    private readonly List<INotification> _pendingNotifications = [];

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Stryker disable once Equality: see docs/tooling/stryker.md, section "3. UnitOfWork Domain Events Filter"
        var domainEntities = dbContext
            .ChangeTracker.Entries<BaseEntity>()
            .Where(x => x.Entity.DomainEvents.Count > 0)
            .ToList();

        var domainEvents = domainEntities.SelectMany(x => x.Entity.DomainEvents).ToList();

        foreach (var entity in domainEntities)
            entity.Entity.ClearDomainEvents();

        var result = await dbContext.SaveChangesAsync(cancellationToken);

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

        return result;
    }

    private static INotification BuildNotification(object domainEvent)
    {
        var notificationType = typeof(DomainEventNotification<>).MakeGenericType(
            domainEvent.GetType()
        );
        return (INotification)Activator.CreateInstance(notificationType, domainEvent)!;
    }
}
