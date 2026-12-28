using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.SuspendFamilyMembership;

public sealed record SuspendFamilyMembershipCommand(
    Guid MembershipId,
    Guid InitiatorUserId,
    string Reason
) : IRequest;
