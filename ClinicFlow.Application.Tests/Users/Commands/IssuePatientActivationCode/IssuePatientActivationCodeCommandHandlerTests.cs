using AwesomeAssertions;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Users.Commands.IssuePatientActivationCode;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Users.Commands.IssuePatientActivationCode;

public class IssuePatientActivationCodeCommandHandlerTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IPatientActivationCodeRepository> _patientActivationCodeRepositoryMock =
        new();
    private readonly Mock<IActivationCodeHasher> _activationCodeHasherMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly IssuePatientActivationCodeCommandHandler _sut;

    public IssuePatientActivationCodeCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<IssuePatientActivationCodeResult>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    Guid _,
                    Func<CancellationToken, Task<IssuePatientActivationCodeResult>> operation,
                    CancellationToken ct
                ) => operation(ct)
            );

        _sut = new IssuePatientActivationCodeCommandHandler(
            _fakeTime,
            _patientRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _userRepositoryMock.Object,
            _patientActivationCodeRepositoryMock.Object,
            _activationCodeHasherMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldIssueActivationCode_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patient = CreatePatient();
        var accountUser = CreatePendingUser();
        var membership = CreateSelfMembership(patient.Id, accountUser.Id);
        var command = CreateCommand(patient.Id);

        PatientActivationCode? capturedCode = null;

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByPatientIdAsync(patient.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(accountUser);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(accountUser.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PatientActivationCode?)null);

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(accountUser.Id, It.IsAny<string>()))
            .Returns("hashed-activation-code");

        _patientActivationCodeRepositoryMock
            .Setup(x =>
                x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>())
            )
            .Callback<PatientActivationCode, CancellationToken>((c, _) => capturedCode = c);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        result.ActivationCode.Should().MatchRegex(@"^\d{8}\z");
        capturedCode.Should().NotBeNull();
        capturedCode.UserId.Should().Be(accountUser.Id);
        capturedCode.CodeHash.Should().Be("hashed-activation-code");
        capturedCode.SupersededAt.Should().Be(null);
        capturedCode.IssuedByUserId.Should().Be(requesterUserId);
        capturedCode.IssuedAt.Should().Be(_fakeTime.GetUtcNow());
        capturedCode
            .ExpiresAt.Should()
            .Be(_fakeTime.GetUtcNow().AddDays(PatientActivationCode.ValidityDays));
    }

    [Fact]
    public async Task Handle_ShouldCallRepositoriesAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patient = CreatePatient();
        var accountUser = CreatePendingUser();
        var membership = CreateSelfMembership(patient.Id, accountUser.Id);
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByPatientIdAsync(patient.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(accountUser);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(accountUser.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PatientActivationCode?)null);

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(accountUser.Id, It.IsAny<string>()))
            .Returns("hashed-activation-code");

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    command.PatientId,
                    It.IsAny<Func<CancellationToken, Task<IssuePatientActivationCodeResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByPatientIdAsync(
                    patient.Id,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.GetActiveByUserIdAsync(accountUser.Id, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldSupersedeExistingActiveCode_WhenActiveCodeExists()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patient = CreatePatient();
        var accountUser = CreatePendingUser();
        var membership = CreateSelfMembership(patient.Id, accountUser.Id);
        var command = CreateCommand(patient.Id);

        var existingCode = PatientActivationCode.Issue(
            accountUser.Id,
            "previous-hash",
            Guid.CreateVersion7(),
            _fakeTime.GetUtcNow().AddHours(-1)
        );

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByPatientIdAsync(patient.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(accountUser);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(accountUser.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingCode);

        _activationCodeHasherMock
            .Setup(x => x.ComputeHash(accountUser.Id, It.IsAny<string>()))
            .Returns("hashed-activation-code");

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        result.ActivationCode.Should().MatchRegex(@"^\d{8}\z");
        existingCode.SupersededAt.Should().Be(_fakeTime.GetUtcNow());

        _patientActivationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenPatientDoesNotExist()
    {
        // Arrange
        var command = CreateCommand(Guid.CreateVersion7());

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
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
                    It.IsAny<Func<CancellationToken, Task<IssuePatientActivationCodeResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByPatientIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.GetActiveByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenActiveSelfMembershipDoesNotExist()
    {
        // Arrange
        var patient = CreatePatient();
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByPatientIdAsync(patient.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(FamilyMembership));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<IssuePatientActivationCodeResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByPatientIdAsync(
                    patient.Id,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.GetActiveByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenAccountUserDoesNotExist()
    {
        // Arrange
        var patient = CreatePatient();
        var accountUserId = Guid.CreateVersion7();
        var membership = CreateSelfMembership(patient.Id, accountUserId);
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByPatientIdAsync(patient.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(User));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<IssuePatientActivationCodeResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByPatientIdAsync(
                    patient.Id,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.GetActiveByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenAccountIsAlreadyActivated()
    {
        // Arrange
        var patient = CreatePatient();
        var accountUser = CreatePendingUser();
        accountUser.Activate("hashed-password", _fakeTime.GetUtcNow());
        var membership = CreateSelfMembership(patient.Id, accountUser.Id);
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByPatientIdAsync(patient.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(accountUser);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.PatientActivationCode.AccountAlreadyActivated);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<IssuePatientActivationCodeResult>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByPatientIdAsync(
                    patient.Id,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(membership.UserId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.GetActiveByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _patientActivationCodeRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<PatientActivationCode>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static IssuePatientActivationCodeCommand CreateCommand(Guid patientId) =>
        new(patientId);

    private Patient CreatePatient() =>
        Patient.CreateProfile(
            PersonName.Create("Rainbow", null, "Dash"),
            new DateOnly(1980, 1, 1),
            BiologicalSex.Female,
            Address.Create("Cloudominium", AddressState.California, "90210", Country.UnitedStates),
            _fakeTime.GetUtcNow().UtcDateTime
        );

    private static User CreatePendingUser() =>
        User.CreatePending(
            EmailAddress.Create("rainbowdash@equestria.com"),
            PhoneNumber.Create("+15551234567")
        );

    private FamilyMembership CreateSelfMembership(Guid patientId, Guid userId) =>
        FamilyMembership.CreateSelf(patientId, userId, _fakeTime.GetUtcNow());
}
