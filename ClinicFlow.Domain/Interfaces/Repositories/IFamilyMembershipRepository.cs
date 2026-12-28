using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;

namespace ClinicFlow.Domain.Interfaces.Repositories;

/// <summary>
/// Repository contract for <see cref="FamilyMembership"/> persistence operations.
/// </summary>
public interface IFamilyMembershipRepository
{
    Task CreateAsync(
        FamilyMembership familyMembership,
        CancellationToken cancellationToken = default
    );
    Task<FamilyMembership?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid?> GetUserIdByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid?> GetPatientIdByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<FamilyMembership?> GetActiveSelfMembershipByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );
    Task<FamilyMembership?> GetActiveSelfMembershipByPatientIdAsync(
        Guid patientId,
        CancellationToken cancellationToken = default
    );
    Task<FamilyMembership?> GetActiveMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Retrieves the legal authority held by a user account through an active or suspended membership over a patient profile.
    /// </summary>
    /// <returns>
    /// The legal authority of the membership, or <c>null</c> if no active or suspended membership exists between the user and the patient.
    /// </returns>
    Task<LegalAuthorityType?> GetActiveOrSuspendedLegalAuthorityAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Checks if a suspended membership exists between a specific user account and patient profile.
    /// </summary>
    Task<bool> HasSuspendedMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Checks if a suspended membership exists between a specific user account and any of the specified patient profiles.
    /// </summary>
    /// <remarks>
    ///  Callers treat a match as a hard block regardless of any duplicate override reason. Allowing an override on the same
    ///  reception flow would let a suspended guardian regain access through a newly created duplicate record.
    ///  Rare legitimate cases, such as twins sharing a birth date and similar name, must be resolved outside the
    ///  standard reception registration flow.
    /// </remarks>
    Task<bool> HasSuspendedMembershipWithAnyPatientAsync(
        Guid guardianUserId,
        IReadOnlyCollection<Guid> patientIds,
        CancellationToken cancellationToken = default
    );

    Task<bool> HasActiveSelfMembershipByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<bool> HasActiveSelfMembershipByPatientIdAsync(
        Guid patientId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Checks if an active membership exists between a specific user account and patient profile.
    /// </summary>
    Task<bool> HasActiveMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Checks if the user account holds the self membership for a specific patient profile.
    /// </summary>
    Task<bool> HasActiveSelfMembershipAsync(
        Guid userId,
        Guid patientId,
        CancellationToken cancellationToken = default
    );

    Task<int> CountActiveFamilyMembersAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Retrieves all historical memberships for a patient profile across all statuses.
    /// </summary>
    Task<IReadOnlyList<FamilyMembership>> GetHistoryByPatientIdAsync(
        Guid patientId,
        CancellationToken cancellationToken = default
    );
}
