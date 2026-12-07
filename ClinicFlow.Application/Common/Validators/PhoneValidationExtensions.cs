using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation;

namespace ClinicFlow.Application.Common.Validators;

public static class PhoneValidationExtensions
{
    public static IRuleBuilderOptions<T, string> ValidPhoneNumber<T>(
        this IRuleBuilderInitial<T, string> ruleBuilder
    ) =>
        ruleBuilder
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .Must(HasMinimumLength)
            .WithMessage(DomainErrors.Validation.ValueTooShort)
            .MaximumLength(PhoneNumber.MaximumLength)
            .WithMessage(DomainErrors.Validation.ValueTooLong)
            .Must(IsValidPhoneFormat)
            .WithMessage(DomainErrors.Validation.InvalidPhoneFormat);

    private static bool HasMinimumLength(string phone) =>
        phone.Trim().Length >= PhoneNumber.MinimumLength;

    private static bool IsValidPhoneFormat(string phone) =>
        !phone.Contains('\n')
        && !phone.Contains('\r')
        && PhoneNumber.PhoneRegex().IsMatch(phone.Trim());
}
