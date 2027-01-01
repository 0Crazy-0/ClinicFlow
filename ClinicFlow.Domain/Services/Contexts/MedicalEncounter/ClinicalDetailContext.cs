using ClinicFlow.Domain.Entities;

namespace ClinicFlow.Domain.Services.Contexts.MedicalEncounter;

/// <summary>
/// Encapsulates the context required to append a clinical detail to a medical record.
/// </summary>
public sealed record class ClinicalDetailContext
{
    public required Doctor InitiatorDoctor { get; init; }
    public required ClinicalFormTemplate Template { get; init; }
}
