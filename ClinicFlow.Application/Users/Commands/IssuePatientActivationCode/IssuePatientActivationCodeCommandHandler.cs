using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.Users.Commands.IssuePatientActivationCode;

public sealed class IssuePatientActivationCodeCommandHandler(
    TimeProvider timeProvider,
    IPatientRepository patientRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IUserRepository userRepository,
    IPatientActivationCodeRepository patientActivationCodeRepository,
    IActivationCodeHasher activationCodeHasher,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<IssuePatientActivationCodeCommand, IssuePatientActivationCodeResult>
{
    /// <inheritdoc />
    public Task<IssuePatientActivationCodeResult> Handle(
        IssuePatientActivationCodeCommand request,
        CancellationToken cancellationToken
    )
    {
        return unitOfWork.ExecuteWithLockAsync(
            request.PatientId,
            async cancellationToken =>
            {
                var patient = await patientRepository.GetByIdAsync(
                    request.PatientId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(Patient),
                        request.PatientId
                    );

                var membership =
                    await familyMembershipRepository.GetActiveSelfMembershipByPatientIdAsync(
                        patient.Id,
                        cancellationToken
                    )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(FamilyMembership),
                        patient.Id
                    );

                var accountUser = await userRepository.GetByIdAsync(
                    membership.UserId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(User),
                        membership.UserId
                    );

                if (accountUser.ActivatedAt is not null)
                    throw new BusinessRuleValidationException(
                        DomainErrors.PatientActivationCode.AccountAlreadyActivated
                    );

                var now = timeProvider.GetUtcNow();

                var activeCode = await patientActivationCodeRepository.GetActiveByUserIdAsync(
                    accountUser.Id,
                    cancellationToken
                );

                activeCode?.Supersede(now);

                var plaintext = ActivationCodeGenerator.Generate();
                var code = PatientActivationCode.Issue(
                    accountUser.Id,
                    activationCodeHasher.ComputeHash(accountUser.Id, plaintext),
                    currentUser.UserId,
                    now
                );

                await patientActivationCodeRepository.CreateAsync(code, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);

                return new IssuePatientActivationCodeResult(plaintext);
            },
            cancellationToken
        );
    }
}
