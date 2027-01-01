using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Services.Args.GuardianInvolvement;
using ClinicFlow.Domain.Services.Contexts.GuardianInvolvement;
using ClinicFlow.Domain.Services.Contexts.MedicalEncounter;
using ClinicFlow.Domain.Services.Policies;

namespace ClinicFlow.Domain.Services;

/// <summary>
/// Domain service responsible for orchestrating the rules around a medical encounter.
/// </summary>
public class MedicalEncounterService(
    MetadataFormValidationPolicy validationPolicy,
    IJsonSchemaValidator jsonSchemaValidator
)
{
    /// <param name="protectedCareCategory">
    /// Sourced from the appointment's <see cref="AppointmentTypeDefinition.ProtectedCareCategory"/>.
    /// </param>
    public static MedicalRecord InitiateMedicalRecord(
        Appointment appointment,
        string chiefComplaint,
        ProtectedCategory? protectedCareCategory = null,
        bool? guardianInitiatedTreatment = null
    )
    {
        ArgumentNullException.ThrowIfNull(appointment);

        if (appointment.Status is not AppointmentStatus.InProgress)
            throw new BusinessRuleValidationException(
                DomainErrors.MedicalEncounter.AppointmentNotInProgress
            );

        return MedicalRecord.Create(
            appointment.PatientId,
            appointment.DoctorId,
            appointment.Id,
            chiefComplaint,
            protectedCareCategory,
            guardianInitiatedTreatment
        );
    }

    public void ValidateAndCompleteRecord(MedicalRecord record, MedicalEncounterContext context)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.ExpectedDoctor);
        ArgumentNullException.ThrowIfNull(context.TargetAppointment);
        ArgumentNullException.ThrowIfNull(context.AppointmentType);
        ArgumentNullException.ThrowIfNull(context.ClinicTimeZone);

        if (record.DoctorId != context.ExpectedDoctor.Id)
            throw new BusinessRuleValidationException(DomainErrors.MedicalEncounter.DoctorMismatch);

        if (record.AppointmentId != context.TargetAppointment.Id)
            throw new BusinessRuleValidationException(
                DomainErrors.MedicalEncounter.AppointmentMismatch
            );

        validationPolicy.Validate(context.AppointmentType, record.ClinicalDetails);

        context.TargetAppointment.Complete(context.CompletedAt, context.ClinicTimeZone);
    }

    public void AppendClinicalDetail(
        MedicalRecord record,
        DynamicClinicalDetail newDetail,
        ClinicalDetailContext context
    )
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(newDetail);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.InitiatorDoctor);
        ArgumentNullException.ThrowIfNull(context.Template);

        if (record.DoctorId != context.InitiatorDoctor.Id)
            throw new BusinessRuleValidationException(DomainErrors.MedicalEncounter.DoctorMismatch);

        if (newDetail.TemplateCode != context.Template.Code)
            throw new BusinessRuleValidationException(DomainErrors.MedicalEncounter.CodeMismatch);

        if (context.Template.JsonSchemaDefinition is not "{}")
        {
            jsonSchemaValidator.ValidateSchema(
                context.Template.JsonSchemaDefinition,
                newDetail.JsonDataPayload
            );
        }

        record.AddClinicalDetail(newDetail);
    }

    public static void RecordGuardianInvolvementDetermination(
        MedicalRecord record,
        Appointment appointment,
        DoctorGuardianInvolvementArgs args,
        DoctorGuardianInvolvementContext context
    )
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(appointment);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.InitiatorDoctor);

        if (record.AppointmentId != appointment.Id)
            throw new BusinessRuleValidationException(
                DomainErrors.MedicalEncounter.AppointmentMismatch
            );

        if (context.InitiatorDoctor.Id != appointment.DoctorId)
            throw new DomainValidationException(DomainErrors.Appointment.UnauthorizedDoctor);

        if (appointment.Status is not (AppointmentStatus.InProgress or AppointmentStatus.Completed))
            throw new BusinessRuleValidationException(
                DomainErrors.MedicalEncounter.AppointmentNotInProgressOrCompleted
            );

        record.SetGuardianInvolvementDetermination(args.GuardianInvolvementDeemedAppropriate);
    }
}
