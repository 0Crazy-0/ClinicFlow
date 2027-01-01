using ClinicFlow.Domain.Common;
using FluentValidation;

namespace ClinicFlow.Application.Users.Commands.IssuePatientActivationCode;

public sealed class IssuePatientActivationCodeCommandValidator
    : AbstractValidator<IssuePatientActivationCodeCommand>
{
    public IssuePatientActivationCodeCommandValidator()
    {
        RuleFor(x => x.PatientId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);
    }
}
