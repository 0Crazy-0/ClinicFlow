using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Services.Args.GuardianNotes;
using ClinicFlow.Domain.Services.Contexts.GuardianNotes;
using ClinicFlow.Domain.Services.Policies;

namespace ClinicFlow.Domain.Services;

/// <summary>
/// Replaces the guardian note of an appointment. First notes require guardian access,
/// edits require the original author, and the patient must be a minor at the scheduled date.
/// </summary>
public static class AppointmentGuardianNotesService
{
    public static void UpdateByGuardian(
        Appointment appointment,
        UpdateGuardianNotesArgs args,
        UpdateGuardianNotesContext context
    )
    {
        ArgumentNullException.ThrowIfNull(appointment);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.TargetPatient);
        ArgumentNullException.ThrowIfNull(context.AppointmentType);
        ArgumentNullException.ThrowIfNull(context.InitiatorMembership);
        ArgumentNullException.ThrowIfNull(context.ClinicTimeZone);

        if (
            context.TargetPatient.Id != appointment.PatientId
            || context.InitiatorMembership.PatientId != appointment.PatientId
        )
            throw new DomainValidationException(DomainErrors.Appointment.DataMismatch);

        var referenceDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(context.ReferenceTime, context.ClinicTimeZone).DateTime
        );

        if (
            !ProtectedCategoryPolicy.IsAppointmentAccessibleToFamilyMember(
                context.AppointmentType.ProtectedCareCategory,
                context.TargetPatient.GetAge(referenceDate),
                appointment.Id,
                appointment.ScheduledByUserId == context.InitiatorMembership.UserId,
                context.AuthorizedCategories,
                context.AuthorizedAppointmentIds
            )
        )
            throw new PatientAccessUnauthorizedException(DomainErrors.Patient.UnauthorizedAccess);

        if (appointment.GuardianNotesAuthorUserId is null)
        {
            context.InitiatorMembership.EnsureGuardianAccess();
        }
        else
        {
            context.InitiatorMembership.EnsureGuardianNotesEditAccess(
                appointment.GuardianNotesAuthorUserId.Value
            );
        }

        if (
            context.TargetPatient.GetAge(appointment.ScheduledDate)
            >= FamilyMembership.MinimumAdultAge
        )
            throw new DomainValidationException(DomainErrors.Appointment.GuardianRequiresMinor);

        appointment.UpdateGuardianNotes(args.Notes, context.InitiatorMembership.UserId);
    }

    /// <remarks>
    /// An already empty note is an authorized no-op because there is nothing owned to clear.
    /// The appointment status gate stays inside the entity. Withdrawing an existing note skips
    /// the protected care gate once the original author is verified, because the operation only
    /// removes the note and returns no protected data. Every other validation still applies.
    /// </remarks>
    public static void ClearByGuardian(Appointment appointment, UpdateGuardianNotesContext context)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.TargetPatient);
        ArgumentNullException.ThrowIfNull(context.AppointmentType);
        ArgumentNullException.ThrowIfNull(context.InitiatorMembership);
        ArgumentNullException.ThrowIfNull(context.ClinicTimeZone);

        if (
            context.TargetPatient.Id != appointment.PatientId
            || context.InitiatorMembership.PatientId != appointment.PatientId
        )
            throw new DomainValidationException(DomainErrors.Appointment.DataMismatch);

        if (appointment.GuardianNotesAuthorUserId is { } authorUserId)
        {
            context.InitiatorMembership.EnsureGuardianNotesEditAccess(authorUserId);

            if (
                context.TargetPatient.GetAge(appointment.ScheduledDate)
                >= FamilyMembership.MinimumAdultAge
            )
                throw new DomainValidationException(DomainErrors.Appointment.GuardianRequiresMinor);
        }
        else
        {
            var referenceDate = DateOnly.FromDateTime(
                TimeZoneInfo.ConvertTime(context.ReferenceTime, context.ClinicTimeZone).DateTime
            );

            if (
                context.InitiatorMembership.Role is not PatientRelationship.Self
                && !ProtectedCategoryPolicy.IsAppointmentAccessibleToFamilyMember(
                    context.AppointmentType.ProtectedCareCategory,
                    context.TargetPatient.GetAge(referenceDate),
                    appointment.Id,
                    appointment.ScheduledByUserId == context.InitiatorMembership.UserId,
                    context.AuthorizedCategories,
                    context.AuthorizedAppointmentIds
                )
            )
                throw new PatientAccessUnauthorizedException(
                    DomainErrors.Patient.UnauthorizedAccess
                );
        }

        appointment.ClearGuardianNotes();
    }
}
