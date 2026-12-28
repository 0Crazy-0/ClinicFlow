using ClinicFlow.Domain.Common;
using FluentValidation;

namespace ClinicFlow.Application.FamilyMemberships.Commands.ReactivateFamilyMembership;

public sealed class ReactivateFamilyMembershipCommandValidator
    : AbstractValidator<ReactivateFamilyMembershipCommand>
{
    public ReactivateFamilyMembershipCommandValidator()
    {
        RuleFor(x => x.MembershipId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);
        RuleFor(x => x.InitiatorUserId)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.InvalidValue);
    }
}
