using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.ValueObjects;
using MediatR;

namespace ClinicFlow.Application.Patients.Commands.ProvisionPatientPortalAccount;

/// <remarks>
/// Does not issue an activation code. Issuing activation codes is the single responsibility of
/// <c>IssuePatientActivationCodeCommand</c>.
/// </remarks>
public sealed class ProvisionPatientPortalAccountCommandHandler(
    TimeProvider timeProvider,
    IPatientRepository patientRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork
) : IRequestHandler<ProvisionPatientPortalAccountCommand, Guid>
{
    /// <inheritdoc />
    public Task<Guid> Handle(
        ProvisionPatientPortalAccountCommand request,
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

                var currentDate = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

                if (
                    patient.GetAge(currentDate)
                    < PatientRegistrationService.MinimumSelfMembershipAge
                )
                    throw new DomainValidationException(
                        DomainErrors.FamilyMembership.PatientTooYoungForSelfMembership
                    );

                if (
                    await familyMembershipRepository.HasActiveSelfMembershipByPatientIdAsync(
                        request.PatientId,
                        cancellationToken
                    )
                )
                    throw new BusinessRuleValidationException(
                        DomainErrors.FamilyMembership.PatientAlreadyHasActiveMembership
                    );

                if (await userRepository.ExistsByEmailAsync(request.Email, cancellationToken))
                    throw new BusinessRuleValidationException(DomainErrors.User.EmailAlreadyExists);

                var email = EmailAddress.Create(request.Email);
                var phone = PhoneNumber.Create(request.Phone);

                var pendingUser = User.CreatePending(email, phone);
                var selfMembership = FamilyMembership.CreateSelf(
                    patient.Id,
                    pendingUser.Id,
                    timeProvider.GetUtcNow()
                );

                await userRepository.CreateAsync(pendingUser, cancellationToken);
                await familyMembershipRepository.CreateAsync(selfMembership, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);

                return pendingUser.Id;
            },
            cancellationToken
        );
    }
}
