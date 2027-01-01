using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.Patients.Commands.CorrectBiologicalSexByDoctor;

public sealed class CorrectBiologicalSexByDoctorCommandHandler(
    TimeProvider timeProvider,
    IPatientRepository patientRepository,
    IDoctorRepository doctorRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<CorrectBiologicalSexByDoctorCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        CorrectBiologicalSexByDoctorCommand request,
        CancellationToken cancellationToken
    )
    {
        var patient = await patientRepository.GetByIdAsync(request.PatientId, cancellationToken)
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Patient),
                request.PatientId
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

        patient.CorrectBiologicalSex(
            request.CorrectedSex,
            request.Reason,
            initiatorDoctor.Id,
            timeProvider.GetUtcNow()
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
