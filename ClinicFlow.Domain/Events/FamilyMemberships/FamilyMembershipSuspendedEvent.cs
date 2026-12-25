using ClinicFlow.Domain.Common;

namespace ClinicFlow.Domain.Events.FamilyMemberships;

/// <summary>
/// Occurs when administrative staff suspends a member's access to a patient.
/// </summary>
public sealed record FamilyMembershipSuspendedEvent(
    Guid InitiatorUserId,
    Guid MembershipId,
    Guid PatientId,
    Guid MemberUserId,
    string Reason,
    DateTimeOffset SuspendedAt
) : IDomainEvent;
