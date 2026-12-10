namespace ClinicFlow.Application.Interfaces;

/// <summary>
/// Computes and verifies keyed HMACs of patient portal activation codes.
/// </summary>
public interface IActivationCodeHasher
{
    string ComputeHash(Guid userId, string activationCode);
    bool Verify(Guid userId, string activationCode, string storedHash);
}
