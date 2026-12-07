using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation;

namespace ClinicFlow.Application.Users.Queries.CheckEmailUniqueness;

public sealed class CheckEmailUniquenessQueryValidator
    : AbstractValidator<CheckEmailUniquenessQuery>
{
    public CheckEmailUniquenessQueryValidator()
    {
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .MaximumLength(EmailAddress.MaximumLength)
            .WithMessage(DomainErrors.Validation.ValueTooLong)
            .Matches(EmailAddress.EmailRegex())
            .WithMessage(DomainErrors.Validation.InvalidValue);
    }
}
