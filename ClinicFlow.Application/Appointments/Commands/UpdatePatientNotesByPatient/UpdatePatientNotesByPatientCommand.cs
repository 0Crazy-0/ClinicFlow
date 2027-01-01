using MediatR;

namespace ClinicFlow.Application.Appointments.Commands.UpdatePatientNotesByPatient;

public sealed record UpdatePatientNotesByPatientCommand(Guid AppointmentId, string Notes)
    : IRequest;
