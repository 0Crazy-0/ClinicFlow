using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.SuspendFamilyMembership;

public sealed record SuspendFamilyMembershipCommand(Guid MembershipId, string Reason) : IRequest;
