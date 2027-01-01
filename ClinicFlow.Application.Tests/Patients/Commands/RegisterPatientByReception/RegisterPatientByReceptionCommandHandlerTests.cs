using AwesomeAssertions;
using ClinicFlow.Application.Common.Utilities;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Patients.Commands.RegisterPatientByReception;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Contexts.Registration;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Patients.Commands.RegisterPatientByReception;

public class RegisterPatientByReceptionCommandHandlerTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IPatientActivationCodeRepository> _activationCodeRepositoryMock = new();
    private readonly Mock<ISsnHasher> _ssnHasherMock = new();
    private readonly Mock<IActivationCodeHasher> _activationCodeHasherMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly RegisterPatientByReceptionCommandHandler _sut;

    public RegisterPatientByReceptionCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    Guid _,
                    Func<CancellationToken, Task<RegisterPatientByReceptionResult>> operation,
                    CancellationToken cancellationToken
                ) => operation(cancellationToken)
            );

        _sut = new RegisterPatientByReceptionCommandHandler(
            _fakeTime,
            _patientRepositoryMock.Object,
            _userRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _activationCodeRepositoryMock.Object,
            _ssnHasherMock.Object,
            _activationCodeHasherMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldRegisterPatient_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand(ssnLast4: "1234");
        Patient? capturedPatient = null;
        User? capturedUser = null;
        FamilyMembership? capturedMembership = null;
        PatientActivationCode? capturedActivationCode = null;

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
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), "1234"))
            .Returns("hashed-ssn-1234");

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), It.IsAny<string>()))
            .Returns("hashed-activation-code");

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        _userRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => capturedUser = u);

        _familyMembershipRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()))
            .Callback<FamilyMembership, CancellationToken>((m, _) => capturedMembership = m);

        _activationCodeRepositoryMock
            .Setup(x =>
                x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>())
            )
            .Callback<PatientActivationCode, CancellationToken>(
                (a, _) => capturedActivationCode = a
            );

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        capturedUser.Should().NotBeNull();
        capturedMembership.Should().NotBeNull();
        capturedActivationCode.Should().NotBeNull();

        result.PatientId.Should().Be(capturedPatient.Id);
        result.ActivationCode.Should().NotBeNullOrWhiteSpace();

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

        capturedUser.Email.Should().Be(EmailAddress.Create(command.Email));
        capturedUser.Phone.Should().Be(PhoneNumber.Create(command.Phone));

        capturedMembership.PatientId.Should().Be(capturedPatient.Id);
        capturedMembership.UserId.Should().Be(capturedUser.Id);
        capturedMembership.Role.Should().Be(PatientRelationship.Self);
        capturedMembership.LegalAuthority.Should().Be(LegalAuthorityType.None);
        capturedMembership.AccessLevel.Should().Be(FamilyMembershipAccessLevel.Full);

        capturedActivationCode.UserId.Should().Be(capturedUser.Id);
        capturedActivationCode.CodeHash.Should().Be("hashed-activation-code");
        capturedActivationCode.IssuedByUserId.Should().Be(requesterUserId);
        capturedActivationCode.IssuedAt.Should().Be(_fakeTime.GetUtcNow());
    }

    [Fact]
    public async Task Handle_ShouldCallRepositoriesAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand(ssnLast4: "1234");
        var fullName = PersonName.Create(command.FirstName, command.MiddleName, command.LastName);
        var expectedLockKey = DeterministicKeyGenerator.FromValue(
            command.DateOfBirth.ToString("O")
        );

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    fullName.SearchName,
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        _ssnHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), "1234"))
            .Returns("hashed-ssn-1234");

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), It.IsAny<string>()))
            .Returns("hashed-activation-code");

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    expectedLockKey,
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()),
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
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRegisterPatient_WhenPatientIsAtMinimumSelfMembershipAge()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var minAgeDateOfBirth = DateOnly
            .FromDateTime(_fakeTime.GetLocalNow().DateTime)
            .AddYears(-PatientRegistrationService.MinimumSelfMembershipAge);

        var command = CreateCommand(ssnLast4: null) with { DateOfBirth = minAgeDateOfBirth };

        Patient? capturedPatient = null;
        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), It.IsAny<string>()))
            .Returns("hashed-activation-code");

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        result.PatientId.Should().Be(capturedPatient.Id);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRegisterPatientWithoutSsnHash_WhenSsnLast4IsNull()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand(ssnLast4: null);
        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: null);
        Patient? capturedPatient = null;

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    It.IsAny<string>(),
                    command.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([candidate]);

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), It.IsAny<string>()))
            .Returns("hashed-activation-code");

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        capturedPatient.SsnLast4Hash.Should().BeNull();
        result.PatientId.Should().Be(capturedPatient.Id);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldRegisterPatient_WhenCandidateSsnDoesNotMatch()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = CreateCommand(ssnLast4: "1234");
        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: "hash-match");
        Patient? capturedPatient = null;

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

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(It.IsAny<Guid>(), It.IsAny<string>()))
            .Returns("hashed-activation-code");

        _patientRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
            .Callback<Patient, CancellationToken>((p, _) => capturedPatient = p);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedPatient.Should().NotBeNull();
        capturedPatient.SsnLast4Hash.Should().Be("hashed-new-patient");
        result.PatientId.Should().Be(capturedPatient.Id);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenPatientIsTooYoungForSelfMembership()
    {
        // Arrange
        var underageDateOfBirth = DateOnly
            .FromDateTime(_fakeTime.GetLocalNow().DateTime)
            .AddYears(-(PatientRegistrationService.MinimumSelfMembershipAge - 1));

        var command = CreateCommand() with { DateOfBirth = underageDateOfBirth };

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.PatientTooYoungForSelfMembership);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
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
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenEmailAlreadyExists()
    {
        // Arrange
        var command = CreateCommand();

        _userRepositoryMock
            .Setup(x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.User.EmailAlreadyExists);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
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
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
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
        var candidate = CreateLowScoreCandidate(command, ssnLast4Hash: "hash-match");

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
                    It.IsAny<Func<CancellationToken, Task<RegisterPatientByReceptionResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _activationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static RegisterPatientByReceptionCommand CreateCommand(
        string? ssnLast4 = "1234",
        string? duplicateOverrideReason = null
    ) =>
        new(
            "Twilight",
            null,
            "Sparkle",
            new DateOnly(1975, 3, 20),
            BiologicalSex.Female,
            "ponyville",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "twilight@clinicflow.test",
            "+15551234567",
            ssnLast4,
            duplicateOverrideReason
        );

    private static PatientDuplicateCandidate CreateLowScoreCandidate(
        RegisterPatientByReceptionCommand command,
        string? ssnLast4Hash
    ) =>
        new()
        {
            PatientId = Guid.CreateVersion7(),
            FullName = PersonName.Create(command.FirstName, command.MiddleName, command.LastName),
            DateOfBirth = command.DateOfBirth,
            SexAtBirth = BiologicalSex.Male,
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
