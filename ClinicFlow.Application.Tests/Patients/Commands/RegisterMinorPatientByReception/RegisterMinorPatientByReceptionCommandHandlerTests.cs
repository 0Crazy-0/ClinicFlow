using AwesomeAssertions;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Patients.Commands.RegisterMinorPatientByReception;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services.Contexts.Registration;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Patients.Commands.RegisterMinorPatientByReception;

public class RegisterMinorPatientByReceptionCommandHandlerTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<ISsnHasher> _ssnHasherMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly RegisterMinorPatientByReceptionCommandHandler _sut;

    public RegisterMinorPatientByReceptionCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Guid _, Func<CancellationToken, Task<Guid>> operation, CancellationToken ct) =>
                    operation(ct)
            );

        _sut = new RegisterMinorPatientByReceptionCommandHandler(
            _fakeTime,
            _patientRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _ssnHasherMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldRegisterMinorPatient_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand();
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );

        Patient? capturedPatient = null;
        FamilyMembership? capturedMembership = null;

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        _ssnHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), command.SsnLast4!))
            .Returns("hashed-ssn-1234");

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        _familyMembershipRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()))
            .Callback<FamilyMembership, CancellationToken>((m, _) => capturedMembership = m);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        result.Should().NotBeEmpty();
        capturedPatient.Should().NotBeNull();
        capturedMembership.Should().NotBeNull();

        result.Should().Be(capturedPatient.Id);
        capturedPatient
            .FullName.Should()
            .Be(PersonName.Create(command.FirstName, command.MiddleName, command.LastName));
        capturedPatient.DateOfBirth.Should().Be(command.DateOfBirth);
        capturedPatient.SexAtBirth.Should().Be(command.SexAtBirth);
        capturedPatient
            .HomeAddress.Should()
            .Be(
                Address.Create(
                    command.AddressLine,
                    command.AddressState,
                    command.AddressPostalCode,
                    command.AddressCountry
                )
            );
        capturedPatient.SsnLast4Hash.Should().Be("hashed-ssn-1234");

        capturedMembership.PatientId.Should().Be(capturedPatient.Id);
        capturedMembership.UserId.Should().Be(command.GuardianUserId);
        capturedMembership.Role.Should().Be(command.Relationship);
        capturedMembership.LegalAuthority.Should().Be(command.LegalAuthority);
        capturedMembership.AccessLevel.Should().Be(FamilyMembershipAccessLevel.Full);
    }

    [Fact]
    public async Task Handle_ShouldCallRepositoriesAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand();
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );

        var fullName = PersonName.Create(command.FirstName, command.MiddleName, command.LastName);
        var expectedLockKey = command.GuardianUserId;

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        _ssnHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), command.SsnLast4!))
            .Returns("hashed-ssn-1234");

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    expectedLockKey,
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    fullName.SearchName,
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRegisterMinorPatient_WhenPatientIsJustUnderAdultAge()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var maxMinorDateOfBirth = DateOnly
            .FromDateTime(_fakeTime.GetLocalNow().DateTime)
            .AddYears(-(DomainRules.AdultAge - 1));

        var command = CreateCommand(ssnLast4: null) with { DateOfBirth = maxMinorDateOfBirth };
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );
        Patient? capturedPatient = null;

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        result.Should().Be(capturedPatient.Id);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRegisterMinorPatientWithoutSsnHash_WhenSsnLast4IsNull()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand(ssnLast4: null);
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );
        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: null);
        Patient? capturedPatient = null;

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([candidate]);

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        capturedPatient.SsnLast4Hash.Should().BeNull();
        result.Should().Be(capturedPatient.Id);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRegisterMinorPatient_WhenCandidateSsnDoesNotMatch()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand();
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );
        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: "hash-match");
        Patient? capturedPatient = null;

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([candidate]);

        _ssnHasherMock.Setup(x => x.ComputeHash(candidate.PatientId, "1234")).Returns("hash-other");

        _ssnHasherMock
            .Setup(x => x.ComputeHash(It.Is<Guid>(id => id != candidate.PatientId), "1234"))
            .Returns("hashed-new-patient");

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        capturedPatient.SsnLast4Hash.Should().Be("hashed-new-patient");
        result.Should().Be(capturedPatient.Id);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenPatientIsAdult()
    {
        // Arrange
        var adultDateOfBirth = DateOnly
            .FromDateTime(_fakeTime.GetLocalNow().DateTime)
            .AddYears(-DomainRules.AdultAge);

        var command = CreateCommand() with { DateOfBirth = adultDateOfBirth };

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.PatientRegistration.MinorRequired);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CountActiveFamilyMembersAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowPrimaryPatientRequiredException_WhenGuardianHasNoActiveSelfMembership()
    {
        // Arrange
        var command = CreateCommand();

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<PrimaryPatientRequiredException>()
            .WithMessage(DomainErrors.Patient.PrimaryPatientRequired);
        exceptionAssertion.Which.UserId.Should().Be(command.GuardianUserId);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CountActiveFamilyMembersAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenGuardianPatientNotFound()
    {
        // Arrange
        var command = CreateCommand();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            Guid.CreateVersion7(),
            command.GuardianUserId
        );

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Patient?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Patient));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CountActiveFamilyMembersAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    It.IsAny<DateOnly>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenSuspendedMembershipExistsForCandidate()
    {
        // Arrange
        var command = CreateCommand();
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );

        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: "hash-match");
        var fullName = PersonName.Create(command.FirstName, command.MiddleName, command.LastName);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([candidate]);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasSuspendedMembershipWithAnyPatientAsync(
                    command.GuardianUserId,
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.SuspendedDuplicateCandidate);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    fullName.SearchName,
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasSuspendedMembershipWithAnyPatientAsync(
                    command.GuardianUserId,
                    It.Is<IReadOnlyCollection<Guid>>(ids =>
                        ids.Count == 1 && ids.Contains(candidate.PatientId)
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _ssnHasherMock.Verify(
            x => x.ComputeHash(It.IsAny<Guid>(), It.IsAny<string>()),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenSuspectedDuplicateMatchesSsn()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand(ssnLast4: "1234");
        var guardianPatient = CreateGuardianPatient();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            command.GuardianUserId
        );
        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: "hash-match");

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([candidate]);

        _ssnHasherMock.Setup(x => x.ComputeHash(candidate.PatientId, "1234")).Returns("hash-match");

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.PatientRegistration.DuplicateSuspected);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static RegisterMinorPatientByReceptionCommand CreateCommand(
        string? ssnLast4 = "1234",
        string? duplicateOverrideReason = null
    ) =>
        new(
            "Spike",
            MiddleName: null,
            "test",
            new DateOnly(1990, 3, 20),
            BiologicalSex.Male,
            "ponyville",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            ssnLast4,
            duplicateOverrideReason,
            Guid.CreateVersion7(),
            PatientRelationship.Parent,
            LegalAuthorityType.Parent
        );

    private Patient CreateGuardianPatient() =>
        Patient.CreateProfile(
            PersonName.Create("Twilight", null, "Sparkle"),
            new DateOnly(1975, 3, 20),
            BiologicalSex.Female,
            Address.Create("ponyville", AddressState.California, "90210", Country.UnitedStates),
            _fakeTime.GetUtcNow().UtcDateTime
        );

    private FamilyMembership CreateGuardianSelfMembership(Guid patientId, Guid userId) =>
        FamilyMembership.CreateSelf(patientId, userId, _fakeTime.GetUtcNow().UtcDateTime);

    private static PatientDuplicateCandidate CreateLowScoreCandidate(
        RegisterMinorPatientByReceptionCommand command,
        string? ssnLast4Hash
    ) =>
        new()
        {
            PatientId = Guid.CreateVersion7(),
            FullName = PersonName.Create(command.FirstName, command.MiddleName, command.LastName),
            DateOfBirth = command.DateOfBirth,
            SexAtBirth = BiologicalSex.Female,
            HomeAddress = Address.Create(
                "999 Different St",
                AddressState.Florida,
                "33101",
                Country.UnitedStates
            ),
            Email = null,
            Phone = null,
            SsnLast4Hash = ssnLast4Hash,
        };
}
