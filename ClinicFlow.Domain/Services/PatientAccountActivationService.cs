using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Services.Args.Activation;
using ClinicFlow.Domain.Services.Contexts.Activation;

namespace ClinicFlow.Domain.Services;

/// <summary>
/// Orchestrates pending patient account activation, coordinating code verification,
/// identity confirmation, failed attempt tracking, and account activation.
/// </summary>
public static class PatientAccountActivationService
{
    public static bool TryActivate(
        User user,
        PatientActivationCode activationCode,
        PatientAccountActivationArgs args,
        PatientAccountActivationContext context
    )
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(activationCode);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(args.NewPasswordHash);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.SelfMembership);
        ArgumentNullException.ThrowIfNull(context.TargetPatient);

        if (
            activationCode.UserId != user.Id
            || context.SelfMembership.UserId != user.Id
            || context.SelfMembership.Role is not PatientRelationship.Self
            || context.SelfMembership.Status is not FamilyMembershipStatus.Active
        )
            throw new DomainValidationException(DomainErrors.Validation.InvalidValue);

        if (context.SelfMembership.PatientId != context.TargetPatient.Id)
            throw new DomainValidationException(DomainErrors.Patient.DataMismatch);

        // User.PasswordHash and User.ActivatedAt are always set together (both null when pending, both populated once activated).
        if (user.ActivatedAt is not null || !user.IsActive)
            throw new BusinessRuleValidationException(DomainErrors.PatientActivationCode.Invalid);

        if (
            !args.IsCodeMatch
            || !activationCode.IsValid(context.ReferenceTime)
            || context.TargetPatient.DateOfBirth != args.DateOfBirth
        )
        {
            activationCode.RecordFailedAttempt();
            return false;
        }

        user.Activate(args.NewPasswordHash, context.ReferenceTime);
        activationCode.Consume(context.ReferenceTime);

        return true;
    }
}
