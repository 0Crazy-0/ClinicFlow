using ClinicFlow.Application.Common.Utilities;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Registration;
using ClinicFlow.Domain.Services.Contexts.Registration;
using ClinicFlow.Domain.ValueObjects;
using MediatR;

namespace ClinicFlow.Application.Patients.Commands.RegisterPatientByReception;

public sealed class RegisterPatientByReceptionCommandHandler(
    TimeProvider timeProvider,
    IPatientRepository patientRepository,
    IUserRepository userRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    IPatientActivationCodeRepository activationCodeRepository,
    ISsnHasher ssnHasher,
    IActivationCodeHasher activationCodeHasher,
    IUnitOfWork unitOfWork
) : IRequestHandler<RegisterPatientByReceptionCommand, RegisterPatientByReceptionResult>
{
    /// <inheritdoc />
    public Task<RegisterPatientByReceptionResult> Handle(
        RegisterPatientByReceptionCommand request,
        CancellationToken cancellationToken
    )
    {
        var patientAge = DomainRules.ComputeAge(
            request.DateOfBirth,
            DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime)
        );

        if (patientAge < PatientRegistrationService.MinimumSelfMembershipAge)
            throw new DomainValidationException(
                DomainErrors.FamilyMembership.PatientTooYoungForSelfMembership
            );

        var fullName = PersonName.Create(request.FirstName, request.MiddleName, request.LastName);
        var lockKey = DeterministicKeyGenerator.FromComposite(
            fullName.SearchName,
            request.DateOfBirth.ToString("O")
        );

        return unitOfWork.ExecuteWithLockAsync(
            lockKey,
            async cancellationToken =>
            {
                if (await userRepository.ExistsByEmailAsync(request.Email, cancellationToken))
                    throw new BusinessRuleValidationException(DomainErrors.User.EmailAlreadyExists);

                var candidates = await patientRepository.GetFuzzyMatchesBySearchNameAsync(
                    fullName.SearchName,
                    request.DateOfBirth,
                    cancellationToken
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

                var email = EmailAddress.Create(request.Email);
                var phone = PhoneNumber.Create(request.Phone);
                var homeAddress = Address.Create(
                    request.AddressLine,
                    request.AddressState,
                    request.AddressPostalCode,
                    request.AddressCountry
                );

                var pendingUser = User.CreatePending(email, phone);
                var referenceTime = timeProvider.GetLocalNow();

                var (patient, user, membership) = PatientRegistrationService.Register(
                    new PatientRegistrationArgs
                    {
                        FirstName = request.FirstName,
                        MiddleName = request.MiddleName,
                        FirstSurname = request.LastName,
                        DateOfBirth = request.DateOfBirth,
                        SexAtBirth = request.SexAtBirth,
                        HomeAddress = homeAddress,
                        Email = email,
                        Phone = phone,
                        DuplicateOverrideReason = request.DuplicateOverrideReason,
                    },
                    new PatientRegistrationContext
                    {
                        DuplicateCandidates = candidatesWithSsnMatches,
                        PendingUser = pendingUser,
                        ReceptionistUserId = request.ReceptionistUserId,
                        ReferenceTime = referenceTime,
                    }
                );

                if (request.SsnLast4 is not null)
                    patient.AssignSsnLast4Hash(ssnHasher.ComputeHash(patient.Id, request.SsnLast4));

                var plaintext = ActivationCodeGenerator.Generate();
                var codeHash = activationCodeHasher.ComputeHash(user.Id, plaintext);
                var activationCode = PatientActivationCode.Issue(
                    user.Id,
                    codeHash,
                    request.ReceptionistUserId,
                    timeProvider.GetUtcNow()
                );

                await patientRepository.CreateAsync(patient, cancellationToken);
                await userRepository.CreateAsync(user, cancellationToken);
                await familyMembershipRepository.CreateAsync(membership, cancellationToken);
                await activationCodeRepository.CreateAsync(activationCode, cancellationToken);

                await unitOfWork.SaveChangesAsync(cancellationToken);

                return new RegisterPatientByReceptionResult(patient.Id, plaintext);
            },
            cancellationToken
        );
    }
}
