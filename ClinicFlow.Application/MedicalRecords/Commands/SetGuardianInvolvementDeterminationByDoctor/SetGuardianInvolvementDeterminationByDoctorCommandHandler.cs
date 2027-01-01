using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.GuardianInvolvement;
using ClinicFlow.Domain.Services.Contexts.GuardianInvolvement;
using MediatR;

namespace ClinicFlow.Application.MedicalRecords.Commands.SetGuardianInvolvementDeterminationByDoctor;

public sealed class SetGuardianInvolvementDeterminationByDoctorCommandHandler(
    IMedicalRecordRepository medicalRecordRepository,
    IAppointmentRepository appointmentRepository,
    IDoctorRepository doctorRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<SetGuardianInvolvementDeterminationByDoctorCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        SetGuardianInvolvementDeterminationByDoctorCommand request,
        CancellationToken cancellationToken
    )
    {
        var record = await medicalRecordRepository.GetByIdAsync(
            request.MedicalRecordId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(MedicalRecord),
                request.MedicalRecordId
            );

        var appointment = await appointmentRepository.GetByIdAsync(
            record.AppointmentId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Appointment),
                record.AppointmentId
            );

        var initiatorDoctor = await doctorRepository.GetByUserIdAsync(
            currentUser.UserId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Doctor),
                currentUser.UserId
            );

        MedicalEncounterService.RecordGuardianInvolvementDetermination(
            record,
            appointment,
            new DoctorGuardianInvolvementArgs
            {
                GuardianInvolvementDeemedAppropriate = request.GuardianInvolvementDeemedAppropriate,
            },
            new DoctorGuardianInvolvementContext { InitiatorDoctor = initiatorDoctor }
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
