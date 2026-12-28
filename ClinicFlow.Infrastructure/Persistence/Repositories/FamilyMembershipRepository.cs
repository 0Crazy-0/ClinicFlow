using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ClinicFlow.Infrastructure.Persistence.Repositories;

/// <summary>
/// Provides the repository implementation for <see cref="FamilyMembership"/> persistence operations.
/// </summary>
public sealed class FamilyMembershipRepository(ApplicationDbContext dbContext)
    : IFamilyMembershipRepository
{
    public Task CreateAsync(
        FamilyMembership familyMembership,
        CancellationToken cancellationToken = default
    )
    {
        if (dbContext.Entry(familyMembership).State is EntityState.Detached)
            dbContext.FamilyMemberships.Add(familyMembership);

        return Task.CompletedTask;
    }

    public async Task<FamilyMembership?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default
    ) => await dbContext.FamilyMemberships.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<Guid?> GetUserIdByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .FamilyMemberships.AsNoTracking()
            .Where(m => m.Id == id)
            .Select(m => (Guid?)m.UserId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Guid?> GetPatientIdByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .FamilyMemberships.AsNoTracking()
            .Where(m => m.Id == id)
            .Select(m => (Guid?)m.PatientId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<FamilyMembership?> GetActiveSelfMembershipByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.FirstOrDefaultAsync(
            m =>
                m.UserId == userId
                && m.Status == FamilyMembershipStatus.Active
                && m.Role == PatientRelationship.Self,
            cancellationToken
        );

    public async Task<FamilyMembership?> GetActiveSelfMembershipByPatientIdAsync(
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.FirstOrDefaultAsync(
            m =>
                m.PatientId == patientId
                && m.Status == FamilyMembershipStatus.Active
                && m.Role == PatientRelationship.Self,
            cancellationToken
        );

    public async Task<FamilyMembership?> GetActiveMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    )
    {
        return await dbContext.FamilyMemberships.FirstOrDefaultAsync(
            m =>
                m.UserId == userId
                && m.PatientId == patientId
                && m.Status == FamilyMembershipStatus.Active,
            cancellationToken
        );
    }

    /// <inheritdoc />
    public async Task<LegalAuthorityType?> GetActiveOrSuspendedLegalAuthorityAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .FamilyMemberships.Where(m =>
                m.UserId == userId
                && m.PatientId == patientId
                && (
                    m.Status == FamilyMembershipStatus.Active
                    || m.Status == FamilyMembershipStatus.Suspended
                )
            )
            .Select(m => (LegalAuthorityType?)m.LegalAuthority)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<bool> HasSuspendedMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.AnyAsync(
            m =>
                m.UserId == userId
                && m.PatientId == patientId
                && m.Status == FamilyMembershipStatus.Suspended,
            cancellationToken
        );

    /// <inheritdoc />
    public async Task<bool> HasSuspendedMembershipWithAnyPatientAsync(
        Guid guardianUserId,
        IReadOnlyCollection<Guid> patientIds,
        CancellationToken cancellationToken = default
    )
    {
        if (patientIds.Count == 0)
            return false;

        return await dbContext.FamilyMemberships.AnyAsync(
            m =>
                m.UserId == guardianUserId
                && m.Status == FamilyMembershipStatus.Suspended
                && patientIds.Contains(m.PatientId),
            cancellationToken
        );
    }

    public async Task<bool> HasActiveSelfMembershipByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.AnyAsync(
            m =>
                m.UserId == userId
                && m.Status == FamilyMembershipStatus.Active
                && m.Role == PatientRelationship.Self,
            cancellationToken
        );

    public async Task<bool> HasActiveSelfMembershipByPatientIdAsync(
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.AnyAsync(
            m =>
                m.PatientId == patientId
                && m.Status == FamilyMembershipStatus.Active
                && m.Role == PatientRelationship.Self,
            cancellationToken
        );

    /// <inheritdoc />
    public async Task<bool> HasActiveMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.AnyAsync(
            m =>
                m.UserId == userId
                && m.PatientId == patientId
                && m.Status == FamilyMembershipStatus.Active,
            cancellationToken
        );

    /// <inheritdoc />
    public async Task<bool> HasActiveSelfMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.FamilyMemberships.AnyAsync(
            m =>
                m.UserId == userId
                && m.PatientId == patientId
                && m.Status == FamilyMembershipStatus.Active
                && m.Role == PatientRelationship.Self,
            cancellationToken
        );

    public async Task<int> CountActiveFamilyMembersAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .FamilyMemberships.AsNoTracking()
            .CountAsync(
                m =>
                    m.UserId == userId
                    && m.Status == FamilyMembershipStatus.Active
                    && m.Role != PatientRelationship.Self,
                cancellationToken
            );

    /// <inheritdoc />
    public async Task<IReadOnlyList<FamilyMembership>> GetHistoryByPatientIdAsync(
        Guid patientId,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .FamilyMemberships.AsNoTracking()
            .Where(m => m.PatientId == patientId)
            .OrderByDescending(m => m.StartedAt)
            .ToListAsync(cancellationToken);
}
