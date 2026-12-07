using AwesomeAssertions;
using ClinicFlow.Application.Patients.Commands.ProvisionPatientPortalAccount;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Patients.Commands.ProvisionPatientPortalAccount;

public class ProvisionPatientPortalAccountCommandHandlerTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly ProvisionPatientPortalAccountCommandHandler _sut;

    public ProvisionPatientPortalAccountCommandHandlerTests()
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

        _sut = new ProvisionPatientPortalAccountCommandHandler(
            _fakeTime,
            _patientRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _userRepositoryMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldProvisionPortalAccount_WhenValidCommand()
    {
        // Arrange
        var patient = CreatePatient(new DateOnly(1980, 1, 1));
        var command = CreateCommand(patient.Id);

        User? capturedUser = null;
        FamilyMembership? capturedMembership = null;

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _userRepositoryMock
            .Setup(x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _userRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => capturedUser = u);

        _familyMembershipRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()))
            .Callback<FamilyMembership, CancellationToken>((m, _) => capturedMembership = m);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        result.Should().NotBeEmpty();
        capturedUser.Should().NotBeNull();
        capturedMembership.Should().NotBeNull();

        result.Should().Be(capturedUser.Id);
        capturedUser.Email.Should().Be(EmailAddress.Create(command.Email));
        capturedUser.Phone.Should().Be(PhoneNumber.Create(command.Phone));
        capturedUser.Role.Should().Be(UserRole.Patient);
        capturedUser.PasswordHash.Should().BeNull();
        capturedUser.ActivatedAt.Should().BeNull();

        capturedMembership.PatientId.Should().Be(patient.Id);
        capturedMembership.UserId.Should().Be(capturedUser.Id);
        capturedMembership.Role.Should().Be(PatientRelationship.Self);
        capturedMembership.LegalAuthority.Should().Be(LegalAuthorityType.None);
        capturedMembership.AccessLevel.Should().Be(FamilyMembershipAccessLevel.Full);
        capturedMembership.StartedAt.Should().Be(_fakeTime.GetUtcNow());
    }

    [Fact]
    public async Task Handle_ShouldCallRepositoriesAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var patient = CreatePatient(new DateOnly(1980, 1, 1));
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _userRepositoryMock
            .Setup(x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    command.PatientId,
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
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
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()),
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
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldProvisionPortalAccount_WhenPatientIsAtMinimumSelfMembershipAge()
    {
        // Arrange
        var minAgeDateOfBirth = DateOnly
            .FromDateTime(_fakeTime.GetLocalNow().DateTime)
            .AddYears(-PatientRegistrationService.MinimumSelfMembershipAge);

        var patient = CreatePatient(minAgeDateOfBirth);
        var command = CreateCommand(patient.Id);

        User? capturedUser = null;
        FamilyMembership? capturedMembership = null;

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _userRepositoryMock
            .Setup(x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _userRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => capturedUser = u);

        _familyMembershipRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()))
            .Callback<FamilyMembership, CancellationToken>((m, _) => capturedMembership = m);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        result.Should().NotBeEmpty();
        capturedUser.Should().NotBeNull();
        capturedMembership.Should().NotBeNull();

        result.Should().Be(capturedUser.Id);
        capturedUser.Email.Should().Be(EmailAddress.Create(command.Email));
        capturedUser.Phone.Should().Be(PhoneNumber.Create(command.Phone));
        capturedUser.Role.Should().Be(UserRole.Patient);
        capturedUser.PasswordHash.Should().BeNull();
        capturedUser.ActivatedAt.Should().BeNull();

        capturedMembership.PatientId.Should().Be(patient.Id);
        capturedMembership.UserId.Should().Be(capturedUser.Id);
        capturedMembership.Role.Should().Be(PatientRelationship.Self);
        capturedMembership.LegalAuthority.Should().Be(LegalAuthorityType.None);
        capturedMembership.AccessLevel.Should().Be(FamilyMembershipAccessLevel.Full);
        capturedMembership.StartedAt.Should().Be(_fakeTime.GetUtcNow());

        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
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
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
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
                x.HasActiveSelfMembershipByPatientIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenPatientIsTooYoungForSelfMembership()
    {
        // Arrange
        var tooYoungDateOfBirth = DateOnly
            .FromDateTime(_fakeTime.GetLocalNow().DateTime)
            .AddYears(-PatientRegistrationService.MinimumSelfMembershipAge)
            .AddDays(1);

        var patient = CreatePatient(tooYoungDateOfBirth);
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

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
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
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
                x.HasActiveSelfMembershipByPatientIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenPatientAlreadyHasActiveSelfMembership()
    {
        // Arrange
        var patient = CreatePatient(new DateOnly(1980, 1, 1));
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.PatientAlreadyHasActiveMembership);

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
            x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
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
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenEmailAlreadyExists()
    {
        // Arrange
        var patient = CreatePatient(new DateOnly(1980, 1, 1));
        var command = CreateCommand(patient.Id);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.PatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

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
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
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
                x.HasActiveSelfMembershipByPatientIdAsync(
                    command.PatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.ExistsByEmailAsync(command.Email, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ProvisionPatientPortalAccountCommand CreateCommand(Guid patientId) =>
        new(patientId, "twilight@equestria.com", "+15551234567");

    private Patient CreatePatient(DateOnly dateOfBirth) =>
        Patient.CreateProfile(
            PersonName.Create("Twilight", null, "Sparkle"),
            dateOfBirth,
            BiologicalSex.Female,
            Address.Create("ponyville", AddressState.California, "90210", Country.UnitedStates),
            _fakeTime.GetUtcNow().UtcDateTime
        );
}
