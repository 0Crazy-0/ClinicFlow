namespace ClinicFlow.Domain.Services.Args.Activation;

public sealed record PatientAccountActivationArgs
{
    public bool IsCodeMatch { get; init; }
    public DateOnly DateOfBirth { get; init; }
    public required string NewPasswordHash { get; init; }
}
