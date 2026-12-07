using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation;

namespace ClinicFlow.Application.Common.Validators;

public static class EmailValidationExtensions
{
    public static IRuleBuilderOptions<T, string> ValidEmailAddress<T>(
        this IRuleBuilderInitial<T, string> ruleBuilder
    ) =>
        ruleBuilder
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .MaximumLength(EmailAddress.MaximumLength)
            .WithMessage(DomainErrors.Validation.ValueTooLong)
            .Must(IsValidEmailFormat)
            .WithMessage(DomainErrors.Validation.InvalidValue);

    private static bool IsValidEmailFormat(string email) =>
        !email.Contains('\n')
        && !email.Contains('\r')
        && EmailAddress.EmailRegex().IsMatch(email.Trim());
}
