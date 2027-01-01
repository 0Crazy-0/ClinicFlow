using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.UpdateGuardianNotesByGuardian;

public sealed record UpdateGuardianNotesByGuardianCommand(Guid AppointmentId, string Notes)
    : IRequest;
