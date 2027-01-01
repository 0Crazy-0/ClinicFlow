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

namespace ClinicFlow.Application.Appointments.Commands.CancelAppointmentByStaff;

public sealed class CancelAppointmentByStaffCommandHandler(
    TimeProvider timeProvider,
    IAppointmentRepository appointmentRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<CancelAppointmentByStaffCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        CancelAppointmentByStaffCommand request,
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

        AppointmentCancellationService.CancelByStaff(
            appointment,
            new StaffCancellationArgs { Reason = request.Reason },
            new StaffCancellationContext
            {
                InitiatorUserId = currentUser.UserId,
                CancelledAt = timeProvider.GetUtcNow(),
            }
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
