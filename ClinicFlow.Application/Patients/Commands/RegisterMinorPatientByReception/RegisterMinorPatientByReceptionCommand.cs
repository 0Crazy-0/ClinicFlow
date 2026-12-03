using ClinicFlow.Domain.Enums;
using MediatR;

namespace ClinicFlow.Application.Patients.Commands.RegisterMinorPatientByReception;

public sealed record RegisterMinorPatientByReceptionCommand(
    Guid ReceptionistUserId,
    string FirstName,
    string? MiddleName,
    string LastName,
    DateOnly DateOfBirth,
    BiologicalSex SexAtBirth,
    string AddressLine,
    AddressState AddressState,
    string AddressPostalCode,
    Country AddressCountry,
    string? SsnLast4,
    string? DuplicateOverrideReason,
    Guid GuardianUserId,
    PatientRelationship Relationship,
    LegalAuthorityType LegalAuthority
) : IRequest<Guid>;
