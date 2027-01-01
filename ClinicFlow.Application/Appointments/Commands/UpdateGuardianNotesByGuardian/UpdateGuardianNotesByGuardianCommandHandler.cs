using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.GuardianNotes;
using ClinicFlow.Domain.Services.Contexts.GuardianNotes;
using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.UpdateGuardianNotesByGuardian;

public sealed class UpdateGuardianNotesByGuardianCommandHandler(
    TimeProvider timeProvider,
    IAppointmentRepository appointmentRepository,
    IPatientRepository patientRepository,
    IAppointmentTypeDefinitionRepository appointmentTypeRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IAppointmentConsentGrantRepository appointmentConsentGrantRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<UpdateGuardianNotesByGuardianCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        UpdateGuardianNotesByGuardianCommand request,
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

                var membership = await familyMembershipRepository.GetActiveMembershipAsync(
                    currentUser.UserId,
                    appointment.PatientId,
                    cancellationToken
                )
                    ?? throw new PatientAccessUnauthorizedException(
                        DomainErrors.Patient.UnauthorizedAccess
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

                var appointmentType = await appointmentTypeRepository.GetByIdIncludingDeletedAsync(
                    appointment.AppointmentTypeId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(AppointmentTypeDefinition),
                        appointment.AppointmentTypeId
                    );

                var referenceTime = timeProvider.GetUtcNow();

                var authorizedCategories =
                    await appointmentConsentGrantRepository.GetEffectiveCategoriesAsync(
                        appointment.PatientId,
                        membership.Id,
                        referenceTime,
                        cancellationToken
                    );

                var authorizedAppointmentIds =
                    await appointmentConsentGrantRepository.GetEffectiveAppointmentIdsAsync(
                        appointment.PatientId,
                        membership.Id,
                        referenceTime,
                        cancellationToken
                    );

                AppointmentGuardianNotesService.UpdateByGuardian(
                    appointment,
                    new UpdateGuardianNotesArgs { Notes = request.Notes },
                    new UpdateGuardianNotesContext
                    {
                        TargetPatient = targetPatient,
                        AppointmentType = appointmentType,
                        InitiatorMembership = membership,
                        ReferenceTime = referenceTime,
                        ClinicTimeZone = timeProvider.LocalTimeZone,
                        AuthorizedCategories = authorizedCategories,
                        AuthorizedAppointmentIds = authorizedAppointmentIds,
                    }
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
