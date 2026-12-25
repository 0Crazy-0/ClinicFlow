using ClinicFlow.Domain.Common;

namespace ClinicFlow.Domain.Events.FamilyMemberships;

/// <summary>
/// Occurs when administrative staff restores a suspended family membership.
/// </summary>
public sealed record FamilyMembershipReactivatedEvent(
    Guid InitiatorUserId,
    Guid MembershipId,
    Guid PatientId,
    Guid MemberUserId,
    DateTimeOffset ReactivatedAt
) : IDomainEvent;
