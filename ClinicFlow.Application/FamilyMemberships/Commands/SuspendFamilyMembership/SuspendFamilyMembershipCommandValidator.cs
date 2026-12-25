using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using FluentValidation;

namespace ClinicFlow.Application.FamilyMemberships.Commands.SuspendFamilyMembership;

public sealed class SuspendFamilyMembershipCommandValidator
    : AbstractValidator<SuspendFamilyMembershipCommand>
{
    public SuspendFamilyMembershipCommandValidator()
    {
        RuleFor(x => x.MembershipId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);
        RuleFor(x => x.InitiatorUserId)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.InvalidValue);
        RuleFor(x => x.Reason)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.ValueRequired)
            .MaximumLength(FamilyMembership.MaxSuspensionReasonLength)
            .WithMessage(DomainErrors.Validation.ValueTooLong);
    }
}
