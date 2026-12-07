using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation;

namespace ClinicFlow.Application.Patients.Commands.ProvisionPatientPortalAccount;

public sealed class ProvisionPatientPortalAccountCommandValidator
    : AbstractValidator<ProvisionPatientPortalAccountCommand>
{
    public ProvisionPatientPortalAccountCommandValidator()
    {
        RuleFor(x => x.PatientId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);

        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .MaximumLength(EmailAddress.MaximumLength)
            .WithMessage(DomainErrors.Validation.ValueTooLong)
            .Matches(EmailAddress.EmailRegex())
            .WithMessage(DomainErrors.Validation.InvalidValue);

        RuleFor(x => x.Phone)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .MinimumLength(PhoneNumber.MinimumLength)
            .WithMessage(DomainErrors.Validation.ValueTooShort)
            .MaximumLength(PhoneNumber.MaximumLength)
            .WithMessage(DomainErrors.Validation.ValueTooLong)
            .Matches(PhoneNumber.PhoneRegex())
            .WithMessage(DomainErrors.Validation.InvalidPhoneFormat);
    }
}
