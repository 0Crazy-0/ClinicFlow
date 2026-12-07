using MediatR;

namespace ClinicFlow.Application.Patients.Commands.ProvisionPatientPortalAccount;

public sealed record ProvisionPatientPortalAccountCommand(
    Guid PatientId,
    string Email,
    string Phone
) : IRequest<Guid>;
