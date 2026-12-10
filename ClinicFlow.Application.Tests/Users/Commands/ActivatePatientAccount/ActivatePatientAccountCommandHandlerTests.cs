using AwesomeAssertions;
using ClinicFlow.Application.Common.Utilities;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Users.Commands.ActivatePatientAccount;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Interfaces.Services;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Users.Commands.ActivatePatientAccount;

public class ActivatePatientAccountCommandHandlerTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IPatientActivationCodeRepository> _patientActivationCodeRepositoryMock =
        new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IActivationCodeHasher> _activationCodeHasherMock = new();
    private readonly Mock<IPasswordHasherService> _passwordHasherServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly ActivatePatientAccountCommandHandler _sut;

    public ActivatePatientAccountCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Guid _, Func<CancellationToken, Task<bool>> operation, CancellationToken ct) =>
                    operation(ct)
            );

        _sut = new ActivatePatientAccountCommandHandler(
            _fakeTime,
            _userRepositoryMock.Object,
            _patientActivationCodeRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _patientRepositoryMock.Object,
            _activationCodeHasherMock.Object,
            _passwordHasherServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldActivateUserAndConsumeCode_WhenCommandIsValid()
    {
        // Arrange
        var user = CreatePendingUser();
        var activeCode = CreateActivationCode(user.Id);
        var patient = CreatePatient();
        var membership = CreateSelfMembership(patient.Id, user.Id);
        var command = CreateCommand(user.Email.Value, patient.DateOfBirth);

        _userRepositoryMock
            .Setup(x => x.GetByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCode);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(user.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _activationCodeHasherMock
            .Setup(x => x.Verify(user.Id, command.Code, activeCode.CodeHash))
            .Returns(true);

        _passwordHasherServiceMock
            .Setup(x => x.Hash(command.NewPassword))
            .Returns("new-hashed-password");

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        user.ActivatedAt.Should().Be(_fakeTime.GetUtcNow());
        user.PasswordHash.Should().Be("new-hashed-password");
        activeCode.ConsumedAt.Should().Be(_fakeTime.GetUtcNow());

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    DeterministicKeyGenerator.FromValue(user.Email.Value),
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldPersistFailedAttemptAndThrow_WhenActivationCodeDoesNotMatch()
    {
        // Arrange
        var user = CreatePendingUser();
        var activeCode = CreateActivationCode(user.Id);
        var patient = CreatePatient();
        var membership = CreateSelfMembership(patient.Id, user.Id);
        var command = CreateCommand(user.Email.Value, patient.DateOfBirth);

        _userRepositoryMock
            .Setup(x => x.GetByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCode);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(user.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _activationCodeHasherMock
            .Setup(x => x.Verify(user.Id, command.Code, activeCode.CodeHash))
            .Returns(false);

        _passwordHasherServiceMock
            .Setup(x => x.Hash(command.NewPassword))
            .Returns("new-hashed-password");

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.PatientActivationCode.Invalid);

        activeCode.FailedAttempts.Should().Be(1);
        user.ActivatedAt.Should().BeNull();
        user.PasswordHash.Should().BeNull();

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    DeterministicKeyGenerator.FromValue(user.Email.Value),
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenUserDoesNotExist()
    {
        // Arrange
        var command = CreateCommand("derpy@equestria.com", new DateOnly(1980, 1, 1));

        _userRepositoryMock
            .Setup(x => x.GetByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.PatientActivationCode.Invalid);

        _patientActivationCodeRepositoryMock.Verify(
            x => x.GetActiveByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenNoActiveCodeExists()
    {
        // Arrange
        var user = CreatePendingUser();
        var command = CreateCommand(user.Email.Value, new DateOnly(1980, 1, 1));

        _userRepositoryMock
            .Setup(x => x.GetByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PatientActivationCode?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.PatientActivationCode.Invalid);

        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenSelfMembershipDoesNotExist()
    {
        // Arrange
        var user = CreatePendingUser();
        var activeCode = CreateActivationCode(user.Id);
        var command = CreateCommand(user.Email.Value, new DateOnly(1980, 1, 1));

        _userRepositoryMock
            .Setup(x => x.GetByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCode);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(user.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(FamilyMembership));

        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenPatientDoesNotExist()
    {
        // Arrange
        var user = CreatePendingUser();
        var activeCode = CreateActivationCode(user.Id);
        var membership = CreateSelfMembership(Guid.CreateVersion7(), user.Id);
        var command = CreateCommand(user.Email.Value, new DateOnly(1980, 1, 1));

        _userRepositoryMock
            .Setup(x => x.GetByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _patientActivationCodeRepositoryMock
            .Setup(x => x.GetActiveByUserIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeCode);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(user.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(membership.PatientId, It.IsAny<CancellationToken>()))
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
                    It.IsAny<Func<CancellationToken, Task<bool>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ActivatePatientAccountCommand CreateCommand(
        string email,
        DateOnly dateOfBirth
    ) => new(email, "12345678", dateOfBirth, "StrongPass!123");

    private static User CreatePendingUser() =>
        User.CreatePending(
            EmailAddress.Create("rainbowdash@equestria.com"),
            PhoneNumber.Create("+15551234567")
        );

    private PatientActivationCode CreateActivationCode(Guid userId) =>
        PatientActivationCode.Issue(
            userId,
            "hashed-activation-code",
            Guid.CreateVersion7(),
            _fakeTime.GetUtcNow()
        );

    private Patient CreatePatient() =>
        Patient.CreateProfile(
            PersonName.Create("Rainbow", null, "Dash"),
            new DateOnly(1980, 1, 1),
            BiologicalSex.Female,
            Address.Create("Cloudominium", AddressState.California, "90210", Country.UnitedStates),
            _fakeTime.GetUtcNow().UtcDateTime
        );

    private FamilyMembership CreateSelfMembership(Guid patientId, Guid userId) =>
        FamilyMembership.CreateSelf(patientId, userId, _fakeTime.GetUtcNow());
}
