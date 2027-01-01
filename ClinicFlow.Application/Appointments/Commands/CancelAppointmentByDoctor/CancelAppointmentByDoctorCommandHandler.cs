using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Cancellation;
using ClinicFlow.Domain.Services.Contexts.Cancellation;
using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.CancelAppointmentByDoctor;

public sealed class CancelAppointmentByDoctorCommandHandler(
    TimeProvider timeProvider,
    IAppointmentRepository appointmentRepository,
    IDoctorRepository doctorRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<CancelAppointmentByDoctorCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        CancelAppointmentByDoctorCommand request,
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

        var initiatorDoctor = await doctorRepository.GetByUserIdAsync(
            currentUser.UserId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Doctor),
                currentUser.UserId
            );

        AppointmentCancellationService.CancelByDoctor(
            appointment,
            new DoctorCancellationArgs { Reason = request.Reason },
            new DoctorCancellationContext
            {
                InitiatorDoctor = initiatorDoctor,
                CancelledAt = timeProvider.GetUtcNow(),
            }
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
