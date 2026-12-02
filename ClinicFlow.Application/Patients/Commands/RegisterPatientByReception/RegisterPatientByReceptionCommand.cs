using ClinicFlow.Domain.Enums;
using MediatR;

namespace ClinicFlow.Application.Patients.Commands.RegisterPatientByReception;

public sealed record RegisterPatientByReceptionCommand(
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
    string Email,
    string Phone,
    string? SsnLast4,
    string? DuplicateOverrideReason
) : IRequest<RegisterPatientByReceptionResult>;
