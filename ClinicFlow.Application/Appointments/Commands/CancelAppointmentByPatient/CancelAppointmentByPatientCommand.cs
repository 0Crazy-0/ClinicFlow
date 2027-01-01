using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.CancelAppointmentByPatient;

public sealed record CancelAppointmentByPatientCommand(Guid AppointmentId, string? Reason)
    : IRequest;
