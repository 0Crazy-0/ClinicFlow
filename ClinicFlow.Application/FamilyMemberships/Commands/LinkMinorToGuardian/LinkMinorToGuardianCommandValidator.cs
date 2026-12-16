using ClinicFlow.Domain.Common;
using FluentValidation;

namespace ClinicFlow.Application.FamilyMemberships.Commands.LinkMinorToGuardian;

public sealed class LinkMinorToGuardianCommandValidator
    : AbstractValidator<LinkMinorToGuardianCommand>
{
    public LinkMinorToGuardianCommandValidator()
    {
        RuleFor(x => x.ReceptionistUserId)
            .NotEmpty()
            .WithMessage(DomainErrors.Validation.InvalidValue);

        RuleFor(x => x.MinorPatientId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);
        RuleFor(x => x.GuardianUserId).NotEmpty().WithMessage(DomainErrors.Validation.InvalidValue);
        RuleFor(x => x.Relationship)
            .IsInEnum()
            .WithMessage(DomainErrors.Validation.InvalidEnumValue);

        RuleFor(x => x.LegalAuthority)
            .IsInEnum()
            .WithMessage(DomainErrors.Validation.InvalidEnumValue);
    }
}
