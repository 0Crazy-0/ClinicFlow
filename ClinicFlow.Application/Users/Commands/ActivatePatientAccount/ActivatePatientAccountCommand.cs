using MediatR;

namespace ClinicFlow.Application.Users.Commands.ActivatePatientAccount;

/// <summary>
/// Activates a pending patient portal account using the activation code issued by reception.
/// </summary>
public sealed record ActivatePatientAccountCommand(
    string Email,
    string Code,
    DateOnly DateOfBirth,
    string NewPassword
) : IRequest;
