using ClinicFlow.Application.Common.Validators;
using FluentValidation;

namespace ClinicFlow.Application.Users.Queries.CheckEmailUniqueness;

public sealed class CheckEmailUniquenessQueryValidator
    : AbstractValidator<CheckEmailUniquenessQuery>
{
    public CheckEmailUniquenessQueryValidator()
    {
        RuleFor(x => x.Email).ValidEmailAddress();
    }
}
