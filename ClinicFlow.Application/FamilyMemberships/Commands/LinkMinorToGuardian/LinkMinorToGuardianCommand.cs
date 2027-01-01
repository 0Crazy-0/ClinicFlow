using ClinicFlow.Domain.Enums;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.LinkMinorToGuardian;

public sealed record LinkMinorToGuardianCommand(
    Guid MinorPatientId,
    Guid GuardianUserId,
    PatientRelationship Relationship,
    LegalAuthorityType LegalAuthority
) : IRequest;
