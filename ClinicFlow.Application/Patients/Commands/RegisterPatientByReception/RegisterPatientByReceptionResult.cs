namespace ClinicFlow.Application.Patients.Commands.RegisterPatientByReception;

public sealed record RegisterPatientByReceptionResult(Guid PatientId, string ActivationCode);
