using MediatR;

namespace ClinicFlow.Application.AppointmentConsentGrants.Commands.RevokeAppointmentConsentGrant;

public sealed record RevokeAppointmentConsentGrantCommand(Guid ConsentGrantId) : IRequest;
