using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.MarkAppointmentAsNoShowByDoctor;

public sealed class MarkAppointmentAsNoShowByDoctorCommandHandler(
    IAppointmentRepository appointmentRepository,
    IDoctorRepository doctorRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<MarkAppointmentAsNoShowByDoctorCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        MarkAppointmentAsNoShowByDoctorCommand request,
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

        var doctor = await doctorRepository.GetByUserIdAsync(currentUser.UserId, cancellationToken)
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Doctor),
                currentUser.UserId
            );

        appointment.MarkAsNoShowByDoctor(doctor.Id);

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
