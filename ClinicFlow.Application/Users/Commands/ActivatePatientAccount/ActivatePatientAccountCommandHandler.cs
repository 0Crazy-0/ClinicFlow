using ClinicFlow.Application.Common.Utilities;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Interfaces.Services;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Activation;
using ClinicFlow.Domain.Services.Contexts.Activation;
using ClinicFlow.Domain.ValueObjects;
using MediatR;

namespace ClinicFlow.Application.Users.Commands.ActivatePatientAccount;

public sealed class ActivatePatientAccountCommandHandler(
    TimeProvider timeProvider,
    IUserRepository userRepository,
    IPatientActivationCodeRepository patientActivationCodeRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IPatientRepository patientRepository,
    IActivationCodeHasher activationCodeHasher,
    IPasswordHasherService passwordHasherService,
    IUnitOfWork unitOfWork
) : IRequestHandler<ActivatePatientAccountCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        ActivatePatientAccountCommand request,
        CancellationToken cancellationToken
    )
    {
        var email = EmailAddress.Create(request.Email);
        var lockKey = DeterministicKeyGenerator.FromValue(email.Value);
        var passwordHash = passwordHasherService.Hash(request.NewPassword);

        var activated = await unitOfWork.ExecuteWithLockAsync(
            lockKey,
            async cancellationToken =>
            {
                var user = await userRepository.GetByEmailAsync(email.Value, cancellationToken)
                    ?? throw new BusinessRuleValidationException(
                        DomainErrors.PatientActivationCode.Invalid
                    );

                var activeCode = await patientActivationCodeRepository.GetActiveByUserIdAsync(
                    user.Id,
                    cancellationToken
                )
                    ?? throw new BusinessRuleValidationException(
                        DomainErrors.PatientActivationCode.Invalid
                    );

                var membership =
                    await familyMembershipRepository.GetActiveSelfMembershipByUserIdAsync(
                        user.Id,
                        cancellationToken
                    )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(FamilyMembership),
                        user.Id
                    );

                var patient = await patientRepository.GetByIdAsync(
                    membership.PatientId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(Patient),
                        membership.PatientId
                    );

                var isCodeMatch = activationCodeHasher.Verify(
                    user.Id,
                    request.Code,
                    activeCode.CodeHash
                );

                var result = PatientAccountActivationService.TryActivate(
                    user,
                    activeCode,
                    new PatientAccountActivationArgs
                    {
                        IsCodeMatch = isCodeMatch,
                        DateOfBirth = request.DateOfBirth,
                        NewPasswordHash = passwordHash,
                    },
                    new PatientAccountActivationContext
                    {
                        SelfMembership = membership,
                        TargetPatient = patient,
                        ReferenceTime = timeProvider.GetUtcNow(),
                    }
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);

                return result;
            },
            cancellationToken
        );

        if (!activated)
            throw new BusinessRuleValidationException(DomainErrors.PatientActivationCode.Invalid);
    }
}
