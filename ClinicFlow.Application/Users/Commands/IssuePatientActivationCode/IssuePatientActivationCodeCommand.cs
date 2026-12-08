using MediatR;

namespace ClinicFlow.Application.Users.Commands.IssuePatientActivationCode;

/// <summary>
/// Issues an 8-digit portal activation code for a patient with an existing pending account.
/// </summary>
public sealed record IssuePatientActivationCodeCommand(Guid ReceptionistUserId, Guid PatientId)
    : IRequest<IssuePatientActivationCodeResult>;
