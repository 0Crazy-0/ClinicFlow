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
using ClinicFlow.Domain.ValueObjects;
using MediatR;

namespace ClinicFlow.Application.Patients.Commands.RegisterMinorPatientByReception;

/// <summary>
/// Registers a dependent minor patient at reception and links them to a guardian's account.
/// </summary>
public sealed class RegisterMinorPatientByReceptionCommandHandler(
    TimeProvider timeProvider,
    IPatientRepository patientRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    ISsnHasher ssnHasher,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<RegisterMinorPatientByReceptionCommand, Guid>
{
    /// <inheritdoc />
    public Task<Guid> Handle(
        RegisterMinorPatientByReceptionCommand request,
        CancellationToken cancellationToken
    )
    {
        var patientAge = DomainRules.ComputeAge(
            request.DateOfBirth,
            DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime)
        );

        if (patientAge >= DomainRules.AdultAge)
            throw new DomainValidationException(DomainErrors.PatientRegistration.MinorRequired);

        var fullName = PersonName.Create(request.FirstName, request.MiddleName, request.LastName);

        return unitOfWork.ExecuteWithLockAsync(
            request.GuardianUserId,
            async cancellationToken =>
            {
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

                var candidates = await patientRepository.GetFuzzyMatchesBySearchNameAsync(
                    fullName.SearchName,
                    request.DateOfBirth,
                    cancellationToken
                );

                var candidateIds = candidates.Select(candidate => candidate.PatientId).ToList();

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

                var candidatesWithSsnMatches = candidates
                    .Select(candidate =>
                        candidate with
                        {
                            SsnLast4Matches =
                                request.SsnLast4 is not null
                                && ssnHasher.ComputeHash(candidate.PatientId, request.SsnLast4)
                                    == candidate.SsnLast4Hash,
                        }
                    )
                    .ToList();

                var homeAddress = Address.Create(
                    request.AddressLine,
                    request.AddressState,
                    request.AddressPostalCode,
                    request.AddressCountry
                );

                var referenceTime = timeProvider.GetLocalNow();

                var (patient, membership) = MinorPatientRegistrationService.Register(
                    new MinorPatientRegistrationArgs
                    {
                        FirstName = request.FirstName,
                        MiddleName = request.MiddleName,
                        FirstSurname = request.LastName,
                        DateOfBirth = request.DateOfBirth,
                        SexAtBirth = request.SexAtBirth,
                        HomeAddress = homeAddress,
                        DuplicateOverrideReason = request.DuplicateOverrideReason,
                        Relationship = request.Relationship,
                        LegalAuthority = request.LegalAuthority,
                    },
                    new MinorPatientRegistrationContext
                    {
                        DuplicateCandidates = candidatesWithSsnMatches,
                        GuardianPatient = guardianPatient,
                        GuardianSelfMembership = guardianSelfMembership,
                        ActiveFamilyMemberCount = activeFamilyMemberCount,
                        ReceptionistUserId = currentUser.UserId,
                        ReferenceTime = referenceTime,
                        ClinicTimeZone = timeProvider.LocalTimeZone,
                    }
                );

                if (request.SsnLast4 is not null)
                    patient.AssignSsnLast4Hash(ssnHasher.ComputeHash(patient.Id, request.SsnLast4));

                await patientRepository.CreateAsync(patient, cancellationToken);
                await familyMembershipRepository.CreateAsync(membership, cancellationToken);

                await unitOfWork.SaveChangesAsync(cancellationToken);

                return patient.Id;
            },
            cancellationToken
        );
    }
}
