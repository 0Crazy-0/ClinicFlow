using ClinicFlow.Domain.Enums;

namespace ClinicFlow.Application.Users.Commands.LoginUser;

public sealed record LoginUserResult(Guid UserId, string Email, UserRole Role, int SessionVersion);
