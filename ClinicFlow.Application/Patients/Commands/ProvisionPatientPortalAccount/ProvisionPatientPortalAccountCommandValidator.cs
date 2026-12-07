using ClinicFlow.Application.Common.Validators;
using ClinicFlow.Domain.Common;
using FluentValidation;

namespace ClinicFlow.Application.Patients.Commands.ProvisionPatientPortalAccount;

public sealed class ProvisionPatientPortalAccountCommandValidator
    : AbstractValidator<ProvisionPatientPortalAccountCommand>
{
    public ProvisionPatientPortalAccountCommandValidator()
    {
        RuleFor(x => x.PatientId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);
        RuleFor(x => x.Email).ValidEmailAddress();

        RuleFor(x => x.Phone).ValidPhoneNumber();
    }
}
