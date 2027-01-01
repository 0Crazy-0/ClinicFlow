using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.CancelAppointmentByDoctor;

public sealed record CancelAppointmentByDoctorCommand(Guid AppointmentId, string? Reason)
    : IRequest;
