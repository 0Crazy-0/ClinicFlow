using ClinicFlow.Domain.Entities;

namespace ClinicFlow.Domain.Services.Contexts.Activation;

/// <summary>
/// Encapsulates the pre-fetched patient and membership state required to activate a pending patient account.
/// </summary>
public sealed record class PatientAccountActivationContext
{
    public required FamilyMembership SelfMembership { get; init; }
    public required Patient TargetPatient { get; init; }
    public DateTimeOffset ReferenceTime { get; init; }
}
