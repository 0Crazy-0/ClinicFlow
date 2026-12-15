using Microsoft.EntityFrameworkCore;

namespace ClinicFlow.Infrastructure.Persistence;

// The lock helpers live in a separate partial file so the unit mutation run can exclude them.
// They require a relational provider (transactions and PostgreSQL advisory locks) and are
// covered by ClinicFlow.Infrastructure.IntegrationTests.
public sealed partial class UnitOfWork
{
    public async Task<TResult> ExecuteWithLockAsync<TResult>(
        Guid lockKey,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default
    )
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        var attempt = 0;
        var result = await strategy.ExecuteAsync(
            async (cancellationToken) =>
            {
                // Stryker disable once all: see docs/tooling/stryker.md, section "5. UnitOfWork Retry ChangeTracker Clear"
                if (attempt++ > 0)
                    dbContext.ChangeTracker.Clear();

                _pendingNotifications.Clear();

                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    cancellationToken
                );

                await AcquireLockAsync(ToStableLong(lockKey), cancellationToken);

                var operationResult = await operation(cancellationToken);

                await transaction.CommitAsync(cancellationToken);
                return operationResult;
            },
            cancellationToken
        );

        foreach (var notification in _pendingNotifications)
            await publisher.Publish(notification, cancellationToken);

        return result;
    }

    public async Task ExecuteWithLockAsync(
        Guid lockKey,
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default
    )
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        var attempt = 0;
        await strategy.ExecuteAsync(
            async (cancellationToken) =>
            {
                // Stryker disable once all: see docs/tooling/stryker.md, section "5. UnitOfWork Retry ChangeTracker Clear"
                if (attempt++ > 0)
                    dbContext.ChangeTracker.Clear();

                _pendingNotifications.Clear();

                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    cancellationToken
                );

                await AcquireLockAsync(ToStableLong(lockKey), cancellationToken);

                await operation(cancellationToken);

                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken
        );

        foreach (var notification in _pendingNotifications)
            await publisher.Publish(notification, cancellationToken);
    }

    private Task<int> AcquireLockAsync(long key, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock({key})",
            cancellationToken
        );

    private static long ToStableLong(Guid guid)
    {
        Span<byte> bytes = stackalloc byte[16];
        guid.TryWriteBytes(bytes);
        var high = BitConverter.ToInt64(bytes[..8]);
        var low = BitConverter.ToInt64(bytes[8..]);
        // Stryker disable once Bitwise: see docs/tooling/stryker.md, section "4. UnitOfWork Advisory Lock Key Conversion"
        return high ^ low;
    }
}
