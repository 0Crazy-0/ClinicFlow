using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.ReactivateFamilyMembership;

public sealed record ReactivateFamilyMembershipCommand(Guid MembershipId, Guid InitiatorUserId)
    : IRequest;
