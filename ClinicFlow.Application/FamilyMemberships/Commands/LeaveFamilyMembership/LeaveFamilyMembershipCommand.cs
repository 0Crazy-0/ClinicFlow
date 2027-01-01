using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.LeaveFamilyMembership;

public sealed record LeaveFamilyMembershipCommand(Guid PatientId) : IRequest;
