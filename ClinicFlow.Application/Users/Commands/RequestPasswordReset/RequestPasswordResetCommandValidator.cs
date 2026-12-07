using ClinicFlow.Application.Common.Validators;
using FluentValidation;

namespace ClinicFlow.Application.Users.Commands.RequestPasswordReset;

public sealed class RequestPasswordResetCommandValidator
    : AbstractValidator<RequestPasswordResetCommand>
{
    public RequestPasswordResetCommandValidator()
    {
        RuleFor(x => x.Email).ValidEmailAddress();
    }
}
