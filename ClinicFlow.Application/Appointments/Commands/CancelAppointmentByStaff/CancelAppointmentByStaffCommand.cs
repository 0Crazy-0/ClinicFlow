using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.CancelAppointmentByStaff;

public sealed record CancelAppointmentByStaffCommand(Guid AppointmentId, string Reason) : IRequest;
