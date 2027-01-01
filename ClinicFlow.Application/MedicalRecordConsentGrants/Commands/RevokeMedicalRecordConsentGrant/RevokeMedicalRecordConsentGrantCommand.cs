using MediatR;

namespace ClinicFlow.Application.MedicalRecordConsentGrants.Commands.RevokeMedicalRecordConsentGrant;

public sealed record RevokeMedicalRecordConsentGrantCommand(Guid ConsentGrantId) : IRequest;
