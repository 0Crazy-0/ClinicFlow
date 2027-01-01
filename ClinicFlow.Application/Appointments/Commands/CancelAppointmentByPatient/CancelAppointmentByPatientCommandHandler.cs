using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Appointments;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Cancellation;
using ClinicFlow.Domain.Services.Contexts.Cancellation;
using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.CancelAppointmentByPatient;

public sealed class CancelAppointmentByPatientCommandHandler(
    TimeProvider timeProvider,
    IAppointmentRepository appointmentRepository,
    IPatientRepository patientRepository,
    IAppointmentTypeDefinitionRepository appointmentTypeRepository,
    IMedicalSpecialtyRepository specialtyRepository,
    IDoctorRepository doctorRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IAppointmentConsentGrantRepository appointmentConsentGrantRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<CancelAppointmentByPatientCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        CancelAppointmentByPatientCommand request,
        CancellationToken cancellationToken
    )
    {
        var patientId = await appointmentRepository.GetPatientIdByIdAsync(
            request.AppointmentId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Appointment),
                request.AppointmentId
            );

        await unitOfWork.ExecuteWithLockAsync(
            patientId,
            async cancellationToken =>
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

                var initiatorMembership = await familyMembershipRepository.GetActiveMembershipAsync(
                    currentUser.UserId,
                    appointment.PatientId,
                    cancellationToken
                )
                    ?? throw new AppointmentCancellationUnauthorizedException(
                        DomainErrors.Appointment.UnauthorizedCancellation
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

                var targetPatient = await patientRepository.GetByIdAsync(
                    appointment.PatientId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(Patient),
                        appointment.PatientId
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

                var doctor = await doctorRepository.GetByIdAsync(
                    appointment.DoctorId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(Doctor),
                        appointment.DoctorId
                    );

                var specialty = await specialtyRepository.GetByIdAsync(
                    doctor.MedicalSpecialtyId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(MedicalSpecialty),
                        doctor.MedicalSpecialtyId
                    );

                AppointmentCancellationService.CancelByPatient(
                    appointment,
                    new PatientCancellationArgs { Reason = request.Reason },
                    new AppointmentCancellationContext
                    {
                        TargetPatient = targetPatient,
                        AppointmentType = appointmentType,
                        Specialty = specialty,
                        InitiatorMembership = initiatorMembership,
                        AuthorizedCategories = authorizedCategories,
                        AuthorizedAppointmentIds = authorizedAppointmentIds,
                        CancelledAt = referenceTime,
                        ClinicTimeZone = timeProvider.LocalTimeZone,
                    }
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
