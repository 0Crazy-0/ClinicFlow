using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Registration;
using ClinicFlow.Domain.Services.Contexts.Registration;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.LinkMinorToGuardian;

/// <summary>
/// Links an existing minor patient to a legal guardian's account as a family member with full access.
/// </summary>
public sealed class LinkMinorToGuardianCommandHandler(
    TimeProvider timeProvider,
    IPatientRepository patientRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<LinkMinorToGuardianCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        LinkMinorToGuardianCommand request,
        CancellationToken cancellationToken
    )
    {
        await unitOfWork.ExecuteWithLockAsync(
            request.GuardianUserId,
            async cancellationToken =>
            {
                var minorPatient = await patientRepository.GetByIdAsync(
                    request.MinorPatientId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(Patient),
                        request.MinorPatientId
                    );

                var guardianSelfMembership =
                    await familyMembershipRepository.GetActiveSelfMembershipByUserIdAsync(
                        request.GuardianUserId,
                        cancellationToken
                    )
                    ?? throw new PrimaryPatientRequiredException(
                        DomainErrors.Patient.PrimaryPatientRequired,
                        request.GuardianUserId
                    );

                var guardianPatient = await patientRepository.GetByIdAsync(
                    guardianSelfMembership.PatientId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(Patient),
                        guardianSelfMembership.PatientId
                    );

                var activeFamilyMemberCount =
                    await familyMembershipRepository.CountActiveFamilyMembersAsync(
                        request.GuardianUserId,
                        cancellationToken
                    );

                if (
                    await familyMembershipRepository.HasActiveMembershipAsync(
                        request.GuardianUserId,
                        request.MinorPatientId,
                        cancellationToken
                    )
                )
                    throw new BusinessRuleValidationException(
                        DomainErrors.FamilyMembership.PatientAlreadyHasActiveMembership
                    );

                if (
                    await familyMembershipRepository.HasSuspendedMembershipAsync(
                        request.GuardianUserId,
                        request.MinorPatientId,
                        cancellationToken
                    )
                )
                    throw new BusinessRuleValidationException(
                        DomainErrors.FamilyMembership.Suspended
                    );

                var candidates = await patientRepository.GetFuzzyMatchesBySearchNameAsync(
                    minorPatient.FullName.SearchName,
                    minorPatient.DateOfBirth,
                    cancellationToken
                );

                var candidateIds = candidates
                    .Where(candidate => candidate.PatientId != minorPatient.Id)
                    .Select(candidate => candidate.PatientId)
                    .ToList();

                if (
                    await familyMembershipRepository.HasSuspendedMembershipWithAnyPatientAsync(
                        request.GuardianUserId,
                        candidateIds,
                        cancellationToken
                    )
                )
                    throw new BusinessRuleValidationException(
                        DomainErrors.FamilyMembership.SuspendedDuplicateCandidate
                    );

                var membership = MinorFamilyLinkService.Link(
                    minorPatient,
                    new MinorFamilyLinkArgs
                    {
                        Relationship = request.Relationship,
                        LegalAuthority = request.LegalAuthority,
                    },
                    new MinorFamilyLinkContext
                    {
                        GuardianPatient = guardianPatient,
                        GuardianSelfMembership = guardianSelfMembership,
                        ActiveFamilyMemberCount = activeFamilyMemberCount,
                        ReceptionistUserId = currentUser.UserId,
                        ReferenceTime = timeProvider.GetUtcNow(),
                        ClinicTimeZone = timeProvider.LocalTimeZone,
                    }
                );

                await familyMembershipRepository.CreateAsync(membership, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
