using MediatR;

namespace ClinicFlow.Application.MedicalRecords.Commands.SetGuardianInvolvementDeterminationByDoctor;

public sealed record SetGuardianInvolvementDeterminationByDoctorCommand(
    Guid MedicalRecordId,
    bool GuardianInvolvementDeemedAppropriate
) : IRequest;
