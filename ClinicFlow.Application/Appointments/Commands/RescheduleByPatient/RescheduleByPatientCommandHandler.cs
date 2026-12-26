using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Appointments;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Interfaces.Services;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Rescheduling;
using ClinicFlow.Domain.Services.Contexts.Rescheduling;
using ClinicFlow.Domain.ValueObjects;
using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.RescheduleByPatient;

/// <summary>
/// Orchestrates rescheduling an appointment initiated by a patient, including penalty checks, doctor slot availability, and conflict checks.
/// </summary>
public sealed class RescheduleByPatientCommandHandler(
    IAppointmentRepository appointmentRepository,
    IPatientRepository patientRepository,
    IDoctorRepository doctorRepository,
    IAppointmentTypeDefinitionRepository appointmentTypeRepository,
    IScheduleRepository scheduleRepository,
    IPatientPenaltyRepository penaltyRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IAppointmentConsentGrantRepository appointmentConsentGrantRepository,
    IRegionalSchedulingService regionalSchedulingService,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork
) : IRequestHandler<RescheduleByPatientCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        RescheduleByPatientCommand request,
        CancellationToken cancellationToken
    )
    {
        var appointment = await appointmentRepository.GetByIdAsync(
            request.AppointmentId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Appointment),
                request.AppointmentId
            );

        var targetPatient = await patientRepository.GetByIdAsync(
            appointment.PatientId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Patient),
                appointment.PatientId
            );

        var targetDoctor = await doctorRepository.GetByIdAsync(
            appointment.DoctorId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Doctor),
                appointment.DoctorId
            );

        var appointmentType = await appointmentTypeRepository.GetByIdAsync(
            appointment.AppointmentTypeId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(AppointmentTypeDefinition),
                appointment.AppointmentTypeId
            );

        var penalties = await penaltyRepository.GetHistoryByPatientIdAsync(
            appointment.PatientId,
            cancellationToken
        );

        var newTimeRange = TimeRange.Create(request.NewStartTime, request.NewEndTime);

        var doctorSchedule = await scheduleRepository.GetActiveByDoctorAndDayAsync(
            appointment.DoctorId,
            request.NewDate.DayOfWeek,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Schedule),
                appointment.DoctorId
            );

        await unitOfWork.ExecuteWithLockAsync(
            appointment.PatientId,
            async cancellationToken =>
            {
                if (
                    await appointmentRepository.HasConflictAsync(
                        appointment.DoctorId,
                        request.NewDate,
                        newTimeRange,
                        request.AppointmentId,
                        cancellationToken
                    )
                )
                {
                    throw new AppointmentConflictException(
                        DomainErrors.Appointment.Conflict,
                        appointment.DoctorId,
                        request.NewDate.ToDateTime(newTimeRange.Start)
                    );
                }

                var clearance = regionalSchedulingService.EnforceSchedulingRegulations(
                    targetDoctor,
                    targetPatient,
                    appointmentType
                );

                var initiatorMembership = await familyMembershipRepository.GetActiveMembershipAsync(
                    request.InitiatorUserId,
                    appointment.PatientId,
                    cancellationToken
                )
                    ?? throw new PatientAccessUnauthorizedException(
                        DomainErrors.Patient.UnauthorizedAccess
                    );

                // A suspended tutor keeps the protection over the appointments they booked.
                var creatorLegalAuthority =
                    await familyMembershipRepository.GetActiveOrSuspendedLegalAuthorityAsync(
                        appointment.ScheduledByUserId,
                        appointment.PatientId,
                        cancellationToken
                    );

                var referenceTime = timeProvider.GetUtcNow();

                var authorizedCategories =
                    await appointmentConsentGrantRepository.GetEffectiveCategoriesAsync(
                        appointment.PatientId,
                        initiatorMembership.Id,
                        referenceTime,
                        cancellationToken
                    );

                var authorizedAppointmentIds =
                    await appointmentConsentGrantRepository.GetEffectiveAppointmentIdsAsync(
                        appointment.PatientId,
                        initiatorMembership.Id,
                        referenceTime,
                        cancellationToken
                    );

                AppointmentReschedulingService.RescheduleByPatient(
                    appointment,
                    new PatientReschedulingArgs
                    {
                        NewDate = request.NewDate,
                        NewTimeSlot = newTimeRange,
                        NewPatientNotes = request.NewPatientNotes,
                    },
                    new PatientReschedulingContext
                    {
                        TargetPatient = targetPatient,
                        AppointmentType = appointmentType,
                        Penalties = penalties,
                        DoctorSchedule = doctorSchedule,
                        InitiatorMembership = initiatorMembership,
                        CreatorLegalAuthority = creatorLegalAuthority,
                        ReferenceTime = referenceTime,
                        AuthorizedCategories = authorizedCategories,
                        AuthorizedAppointmentIds = authorizedAppointmentIds,
                        ClinicTimeZone = timeProvider.LocalTimeZone,
                    },
                    clearance
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
