using MediatR;

namespace ClinicFlow.Application.Users.Commands.ChangePassword;

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : IRequest;
