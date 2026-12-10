using ClinicFlow.Application.Common.Validators;
using ClinicFlow.Domain.Common;
using FluentValidation;

namespace ClinicFlow.Application.Users.Commands.ActivatePatientAccount;

public sealed class ActivatePatientAccountCommandValidator
    : AbstractValidator<ActivatePatientAccountCommand>
{
    public ActivatePatientAccountCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.Email).ValidEmailAddress();

        RuleFor(x => x.Code)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .Matches(@"^[0-9]{8}\z")
            .WithMessage(DomainErrors.Validation.InvalidValue);

        RuleFor(x => x.DateOfBirth)
            .NotEqual(default(DateOnly))
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .LessThanOrEqualTo(_ => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
            .WithMessage(DomainErrors.Validation.ValueCannotBeInFuture);

        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .MinimumLength(8)
            .WithMessage(DomainErrors.Validation.ValueTooShort);
    }
}
