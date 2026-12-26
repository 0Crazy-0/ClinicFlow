using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Events.FamilyMemberships;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;

namespace ClinicFlow.Domain.Entities;

/// <summary>
/// Represents the temporal membership relationship between a user account and a patient profile.
/// </summary>
public class FamilyMembership : BaseEntity
{
    public const int MinimumAgeToLeave = DomainRules.AdultAge;
    public const int MinimumAdultAge = DomainRules.AdultAge;
    public const int MaxSuspensionReasonLength = 500;

    /// <summary>
    /// Maximum number of memberships in Active status a guardian account may hold.
    /// </summary>
    public const int MaxActiveFamilyMembers = 15;
    public Guid PatientId { get; private set; }

    public Guid UserId { get; private set; }

    public PatientRelationship Role { get; private set; }

    /// <summary>
    /// Defines whether the member holds legal authority over the linked patient.
    /// </summary>
    /// <remarks>
    /// The meaning and coherence rules of this value are described in
    /// <see cref="LegalAuthorityType"/>.
    /// </remarks>
    public LegalAuthorityType LegalAuthority { get; private set; }

    public FamilyMembershipStatus Status { get; private set; }

    public FamilyMembershipAccessLevel AccessLevel { get; private set; }

    private readonly List<AppointmentCategory> _allowedAppointmentCategories = [];

    /// <summary>
    /// Lists the categories the family member is allowed to schedule appointments
    /// for when <see cref="AccessLevel"/> is
    /// <see cref="FamilyMembershipAccessLevel.Restricted"/>. An empty collection
    /// means the member cannot schedule any appointment at all; this is
    /// intentional, not a permissive fallback.
    /// </summary>
    /// <remarks>
    /// Protection status never filters scheduling. A category granted here opens
    /// both routine and protected <see cref="AppointmentTypeDefinition"/> entries
    /// of that category;
    /// <see cref="AppointmentTypeDefinition.ProtectedCareCategory"/> governs
    /// record visibility only, as enforced by
    /// <see cref="Services.Policies.ProtectedCategoryPolicy"/>.
    /// </remarks>
    public IReadOnlyCollection<AppointmentCategory> AllowedAppointmentCategories =>
        _allowedAppointmentCategories.AsReadOnly();

    public DateTimeOffset StartedAt { get; private set; }

    /// <remarks>
    /// Null while the membership is Active or Suspended. Populated when the membership transitions to Revoked, Left, or Closed.
    /// </remarks>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <remarks>
    /// The three suspension values describe the most recent suspension. They are preserved
    /// after reactivation and overwritten by the next suspension.
    /// </remarks>
    public DateTimeOffset? SuspendedAt { get; private set; }

    public Guid? SuspendedByUserId { get; private set; }

    public string? SuspensionReason { get; private set; }

    // EF Core parameterless constructor
    private FamilyMembership() { }

    private FamilyMembership(
        Guid patientId,
        Guid userId,
        PatientRelationship role,
        LegalAuthorityType legalAuthority,
        FamilyMembershipAccessLevel accessLevel,
        DateTimeOffset startedAt
    )
        : this()
    {
        PatientId = patientId;
        UserId = userId;
        Role = role;
        LegalAuthority = legalAuthority;
        AccessLevel = accessLevel;
        Status = FamilyMembershipStatus.Active;
        StartedAt = startedAt;
    }

    /// <summary>
    /// Creates a self membership link for the primary account owner on their own patient profile.
    /// </summary>
    internal static FamilyMembership CreateSelf(
        Guid patientId,
        Guid userId,
        DateTimeOffset referenceTime
    )
    {
        Guard.NotEmpty(patientId);
        Guard.NotEmpty(userId);
        Guard.NotDefault(referenceTime);

        return new FamilyMembership(
            patientId,
            userId,
            PatientRelationship.Self,
            LegalAuthorityType.None,
            FamilyMembershipAccessLevel.Full,
            referenceTime
        );
    }

    /// <summary>
    /// Creates a family member membership for a patient under the adult age, always with full access.
    /// </summary>
    /// <remarks>
    /// A minor's profile must remain fully manageable by their legal guardian, so the
    /// access level is not a parameter. Role, authority and age coherence is validated
    /// as described in <see cref="LegalAuthorityType"/>.
    /// </remarks>
    internal static FamilyMembership CreateMinorFamilyMember(
        Guid patientId,
        Guid ownerUserId,
        PatientRelationship role,
        LegalAuthorityType legalAuthority,
        int patientAge,
        DateTimeOffset referenceTime
    )
    {
        Guard.NotEmpty(patientId);
        Guard.NotEmpty(ownerUserId);
        Guard.IsDefined(role);
        Guard.IsDefined(legalAuthority);
        Guard.NotDefault(referenceTime);

        if (role is PatientRelationship.Self)
            throw new DomainValidationException(DomainErrors.FamilyMembership.CannotBeSelf);

        if (patientAge >= MinimumAdultAge)
            throw new DomainValidationException(DomainErrors.FamilyMembership.PatientMustBeMinor);

        if (
            legalAuthority is LegalAuthorityType.Parent && role is not PatientRelationship.Parent
            || legalAuthority is LegalAuthorityType.Guardian
                && role is not (PatientRelationship.Other or PatientRelationship.Sibling)
        )
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.InvalidLegalAuthorityForRole
            );

        if (legalAuthority is LegalAuthorityType.None)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.MinorRequiresLegalAuthority
            );

        return new FamilyMembership(
            patientId,
            ownerUserId,
            role,
            legalAuthority,
            FamilyMembershipAccessLevel.Full,
            referenceTime
        );
    }

    /// <summary>
    /// Creates a family member membership for an adult patient without legal authority.
    /// </summary>
    /// <remarks>
    /// Legal authority requires a minor patient, so an adult membership never carries one
    /// and the authority is not a parameter.
    /// </remarks>
    internal static FamilyMembership CreateAdultFamilyMember(
        Guid patientId,
        Guid ownerUserId,
        PatientRelationship role,
        FamilyMembershipAccessLevel accessLevel,
        int patientAge,
        DateTimeOffset referenceTime
    )
    {
        Guard.NotEmpty(patientId);
        Guard.NotEmpty(ownerUserId);
        Guard.IsDefined(role);
        Guard.IsDefined(accessLevel);
        Guard.NotDefault(referenceTime);

        if (role is PatientRelationship.Self)
            throw new DomainValidationException(DomainErrors.FamilyMembership.CannotBeSelf);

        if (patientAge < MinimumAdultAge)
            throw new DomainValidationException(DomainErrors.FamilyMembership.PatientMustBeAdult);

        if (accessLevel is FamilyMembershipAccessLevel.Unspecified)
            throw new DomainValidationException(DomainErrors.Validation.ValueRequired);

        return new FamilyMembership(
            patientId,
            ownerUserId,
            role,
            LegalAuthorityType.None,
            accessLevel,
            referenceTime
        );
    }

    /// <remarks>
    /// The access level of a patient under <see cref="MinimumAdultAge"/> is
    /// immutable: their membership must remain at
    /// <see cref="FamilyMembershipAccessLevel.Full"/> while the patient is a
    /// minor, so any change attempt is rejected regardless of the target level.
    /// </remarks>
    public void ChangeAccessLevel(
        FamilyMembershipAccessLevel newAccessLevel,
        int patientAge,
        bool requesterIsAuthorized
    )
    {
        Guard.IsDefined(newAccessLevel);

        if (newAccessLevel is FamilyMembershipAccessLevel.Unspecified)
            throw new DomainValidationException(DomainErrors.Validation.ValueRequired);

        if (Role is PatientRelationship.Self)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CannotChangeAccessLevelOfSelf
            );

        if (patientAge < MinimumAdultAge)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CannotChangeAccessLevelWhileMinor
            );

        if (!requesterIsAuthorized)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.UnauthorizedAccessLevelChange
            );

        if (AccessLevel == newAccessLevel)
            throw new DomainValidationException(DomainErrors.FamilyMembership.AccessLevelUnchanged);

        if (
            newAccessLevel is not FamilyMembershipAccessLevel.Restricted
            && _allowedAppointmentCategories.Count > 0
        )
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CannotChangeAccessLevelWithCategoriesConfigured
            );

        AccessLevel = newAccessLevel;
    }

    public void AddAllowedAppointmentCategory(
        AppointmentCategory category,
        bool requesterIsAuthorized
    )
    {
        Guard.IsDefined(category);

        if (!requesterIsAuthorized)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.UnauthorizedCategoryListChange
            );

        if (AccessLevel is not FamilyMembershipAccessLevel.Restricted)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.OnlyRestrictedCanHaveCategoryList
            );

        if (_allowedAppointmentCategories.Contains(category))
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CategoryAlreadyAllowed
            );

        _allowedAppointmentCategories.Add(category);
    }

    public void RemoveAllowedAppointmentCategory(
        AppointmentCategory category,
        bool requesterIsAuthorized
    )
    {
        Guard.IsDefined(category);

        if (!requesterIsAuthorized)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.UnauthorizedCategoryListChange
            );

        if (AccessLevel is not FamilyMembershipAccessLevel.Restricted)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.OnlyRestrictedCanHaveCategoryList
            );

        if (!_allowedAppointmentCategories.Remove(category))
            throw new DomainValidationException(DomainErrors.FamilyMembership.CategoryNotFound);
    }

    /// <summary>
    /// Validates that the membership access level allows reading the linked patient's medical records.
    /// Only Full or ViewOnly access levels are authorized, so a family member can consult records
    /// of related patients; otherwise throws a validation exception.
    /// </summary>
    public void EnsureMedicalRecordsAccess()
    {
        if (
            AccessLevel
            is not (FamilyMembershipAccessLevel.Full or FamilyMembershipAccessLevel.ViewOnly)
        )
            throw new DomainValidationException(DomainErrors.MedicalRecord.UnauthorizedAccess);
    }

    /// <summary>
    /// Validates that the membership allows operating on an appointment of the given category,
    /// whether scheduling, rescheduling, or cancelling.
    /// The patient themselves are never subject to access levels. Full and AppointmentOnly
    /// members may operate on any category, while Restricted members are limited to the
    /// categories in <see cref="AllowedAppointmentCategories"/>. Every other level is denied.
    /// </summary>
    public void EnsureAppointmentAccess(AppointmentCategory category)
    {
        Guard.IsDefined(category);

        if (
            Role is PatientRelationship.Self
            || AccessLevel
                is FamilyMembershipAccessLevel.Full
                    or FamilyMembershipAccessLevel.AppointmentOnly
            || (
                AccessLevel is FamilyMembershipAccessLevel.Restricted
                && _allowedAppointmentCategories.Contains(category)
            )
        )
            return;

        throw new PatientAccessUnauthorizedException(DomainErrors.Patient.UnauthorizedAccess);
    }

    /// <summary>
    /// Lists the appointment categories visible to the membership in appointment listings.
    /// Full and ViewOnly members see every category, while Restricted members only see the
    /// categories in <see cref="AllowedAppointmentCategories"/>, so an empty collection
    /// sees nothing. Every other level is denied.
    /// </summary>
    public IReadOnlyCollection<AppointmentCategory> GetVisibleAppointmentCategories() =>
        AccessLevel switch
        {
            FamilyMembershipAccessLevel.Full or FamilyMembershipAccessLevel.ViewOnly =>
                Enum.GetValues<AppointmentCategory>(),

            FamilyMembershipAccessLevel.Restricted => [.. AllowedAppointmentCategories],
            _ => throw new DomainValidationException(DomainErrors.Appointment.UnauthorizedAccess),
        };

    /// <summary>
    /// Validates that the membership may act as a guardian (scheduling, rescheduling and
    /// guardian notes). Requires current Parent or Guardian authority with Full access.
    /// The patient themselves never act as guardian.
    /// </summary>
    public void EnsureGuardianAccess()
    {
        if (
            Role is PatientRelationship.Self
            || LegalAuthority is not (LegalAuthorityType.Parent or LegalAuthorityType.Guardian)
            || AccessLevel is not FamilyMembershipAccessLevel.Full
        )
            throw new PatientAccessUnauthorizedException(DomainErrors.Patient.UnauthorizedAccess);
    }

    /// <summary>
    /// Validates that the membership may edit an existing guardian note. Requires guardian
    /// access plus the original author.
    /// </summary>
    public void EnsureGuardianNotesEditAccess(Guid currentAuthorUserId)
    {
        Guard.NotEmpty(currentAuthorUserId);

        EnsureGuardianAccess();

        if (UserId != currentAuthorUserId)
            throw new PatientAccessUnauthorizedException(DomainErrors.Patient.UnauthorizedAccess);
    }

    public void EnsurePatientNotesWrite()
    {
        if (Role is not PatientRelationship.Self)
            throw new PatientAccessUnauthorizedException(DomainErrors.Patient.UnauthorizedAccess);
    }

    /// <summary>
    /// Validates that the membership may sign a consent grant over the patient's protected
    /// record. Requires the patient's own active Self membership, so only the minor patient
    /// can authorize disclosure of their protected care under
    /// <see href="https://leginfo.legislature.ca.gov/faces/codes_displaySection.xhtml?lawCode=CIV&sectionNum=56.11">Cal. Civ. Code § 56.11(b)(3)(A)</see>.
    /// </summary>
    internal void EnsureConsentGrantSigner(
        Guid requesterUserId,
        Guid patientId,
        string unauthorizedCreationCode
    )
    {
        Guard.NotEmpty(requesterUserId);
        Guard.NotEmpty(patientId);
        Guard.NotNullOrWhiteSpace(unauthorizedCreationCode);

        if (
            Status is not FamilyMembershipStatus.Active
            || PatientId != patientId
            || Role is not PatientRelationship.Self
            || UserId != requesterUserId
        )
            throw new DomainValidationException(unauthorizedCreationCode);
    }

    /// <summary>
    /// Validates that the membership may receive access to a protected record through a
    /// consent grant. Requires an active membership over the same patient with a role other
    /// than Self, since the patient authorizes a family member, never themselves.
    /// </summary>
    internal void EnsureConsentGrantRecipient(
        Guid patientId,
        string recipientMustBeActiveCode,
        string recipientPatientMismatchCode,
        string recipientCannotBeSelfCode
    )
    {
        Guard.NotEmpty(patientId);
        Guard.NotNullOrWhiteSpace(recipientMustBeActiveCode);
        Guard.NotNullOrWhiteSpace(recipientPatientMismatchCode);
        Guard.NotNullOrWhiteSpace(recipientCannotBeSelfCode);

        if (Status is not FamilyMembershipStatus.Active)
            throw new DomainValidationException(recipientMustBeActiveCode);

        if (PatientId != patientId)
            throw new DomainValidationException(recipientPatientMismatchCode);

        if (Role is PatientRelationship.Self)
            throw new DomainValidationException(recipientCannotBeSelfCode);
    }

    public void Revoke(
        Guid requesterUserId,
        bool patientHasOwnSelfMembership,
        bool hasUpcomingAppointmentRequiringGuardianForMinor,
        DateTimeOffset referenceTime
    )
    {
        Guard.NotEmpty(requesterUserId);
        Guard.NotDefault(referenceTime);

        if (UserId != requesterUserId)
            throw new DomainValidationException(DomainErrors.FamilyMembership.UnauthorizedRemoval);

        if (Role is PatientRelationship.Self)
            throw new DomainValidationException(DomainErrors.FamilyMembership.CannotRemoveSelf);

        if (Status is FamilyMembershipStatus.Suspended)
            throw new DomainValidationException(DomainErrors.FamilyMembership.Suspended);

        if (Status is not FamilyMembershipStatus.Active)
            throw new DomainValidationException(DomainErrors.FamilyMembership.AlreadyTerminated);

        if (!patientHasOwnSelfMembership)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CannotRemoveWithoutOwnSelf
            );

        if (hasUpcomingAppointmentRequiringGuardianForMinor)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CannotRemoveWithUpcomingAppointments
            );

        if (referenceTime <= StartedAt)
            throw new DomainValidationException(
                DomainErrors.Validation.EndTimeMustBeAfterStartTime
            );

        Status = FamilyMembershipStatus.Revoked;
        EndedAt = referenceTime;
    }

    public void Leave(int memberAge, DateTimeOffset referenceTime)
    {
        Guard.NotDefault(referenceTime);

        if (Role is PatientRelationship.Self)
            throw new DomainValidationException(DomainErrors.FamilyMembership.CannotLeaveSelf);

        if (Status is FamilyMembershipStatus.Suspended)
            throw new DomainValidationException(DomainErrors.FamilyMembership.Suspended);

        if (Status is not FamilyMembershipStatus.Active)
            throw new DomainValidationException(DomainErrors.FamilyMembership.AlreadyTerminated);

        if (memberAge < MinimumAgeToLeave)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.MemberMustBeAdultToLeave
            );

        if (referenceTime <= StartedAt)
            throw new DomainValidationException(
                DomainErrors.Validation.EndTimeMustBeAfterStartTime
            );

        Status = FamilyMembershipStatus.Left;
        EndedAt = referenceTime;
    }

    public void CloseSelfMembership(DateTimeOffset referenceTime)
    {
        Guard.NotDefault(referenceTime);

        if (Role is not PatientRelationship.Self)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CanOnlyCloseSelfMembership
            );

        if (Status is not FamilyMembershipStatus.Active)
            throw new DomainValidationException(DomainErrors.FamilyMembership.AlreadyTerminated);

        if (referenceTime <= StartedAt)
            throw new DomainValidationException(
                DomainErrors.Validation.EndTimeMustBeAfterStartTime
            );

        Status = FamilyMembershipStatus.Closed;
        EndedAt = referenceTime;
    }

    /// <summary>
    /// Blocks the member's access to the linked patient without ending the membership.
    /// Only administrative staff may suspend, and never a Self membership.
    /// </summary>
    /// <remarks>
    /// Meant for restrictions imposed on the member, such as a court order, so it does not
    /// depend on the patient's own account, other guardians or upcoming appointments.
    /// </remarks>
    public void Suspend(
        Guid initiatorUserId,
        UserRole initiatorRole,
        string reason,
        DateTimeOffset referenceTime
    )
    {
        Guard.NotEmpty(initiatorUserId);
        Guard.IsDefined(initiatorRole);
        Guard.NotNullOrWhiteSpace(reason);
        Guard.NotDefault(referenceTime);

        if (initiatorRole is not (UserRole.Admin or UserRole.Receptionist))
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.UnauthorizedSuspensionChange
            );

        if (Role is PatientRelationship.Self)
            throw new DomainValidationException(DomainErrors.FamilyMembership.CannotSuspendSelf);

        if (Status is FamilyMembershipStatus.Suspended)
            throw new DomainValidationException(DomainErrors.FamilyMembership.Suspended);

        if (Status is not FamilyMembershipStatus.Active)
            throw new DomainValidationException(DomainErrors.FamilyMembership.AlreadyTerminated);

        if (reason.Length > MaxSuspensionReasonLength)
            throw new DomainValidationException(DomainErrors.Validation.ValueTooLong);

        Status = FamilyMembershipStatus.Suspended;
        SuspendedAt = referenceTime;
        SuspendedByUserId = initiatorUserId;
        SuspensionReason = reason;

        AddDomainEvent(
            new FamilyMembershipSuspendedEvent(
                initiatorUserId,
                Id,
                PatientId,
                UserId,
                reason,
                referenceTime
            )
        );
    }

    /// <summary>
    /// Returns a suspended membership to Active status.
    /// </summary>
    /// <remarks>
    /// Suspended memberships do not count towards <see cref="MaxActiveFamilyMembers"/>,
    /// so the limit is verified again here.
    /// </remarks>
    public void Reactivate(
        Guid initiatorUserId,
        UserRole initiatorRole,
        bool memberHasActiveSelfMembership,
        int activeFamilyMemberCount,
        DateTimeOffset referenceTime
    )
    {
        Guard.NotEmpty(initiatorUserId);
        Guard.IsDefined(initiatorRole);
        Guard.NotDefault(referenceTime);

        if (initiatorRole is not (UserRole.Admin or UserRole.Receptionist))
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.UnauthorizedSuspensionChange
            );

        if (Status is not FamilyMembershipStatus.Suspended)
            throw new DomainValidationException(DomainErrors.FamilyMembership.NotSuspended);

        if (!memberHasActiveSelfMembership)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.CannotReactivateWithoutOwnerSelf
            );

        if (activeFamilyMemberCount >= MaxActiveFamilyMembers)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.MaxActiveFamilyMembersExceeded
            );

        Status = FamilyMembershipStatus.Active;

        AddDomainEvent(
            new FamilyMembershipReactivatedEvent(
                initiatorUserId,
                Id,
                PatientId,
                UserId,
                referenceTime
            )
        );
    }
}
