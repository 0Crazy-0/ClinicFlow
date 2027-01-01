using AwesomeAssertions;
using ClinicFlow.Application.FamilyMemberships.Commands.RevokeFamilyMember;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.FamilyMemberships.Commands.RevokeFamilyMember;

public class RevokeFamilyMemberCommandHandlerTests
{
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IAppointmentRepository> _appointmentRepositoryMock = new();
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly RevokeFamilyMemberCommandHandler _sut;

    public RevokeFamilyMemberCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    IReadOnlyCollection<Guid> _,
                    Func<CancellationToken, Task> operation,
                    CancellationToken cancellationToken
                ) => operation(cancellationToken)
            );

        _sut = new RevokeFamilyMemberCommandHandler(
            _familyMembershipRepositoryMock.Object,
            _appointmentRepositoryMock.Object,
            _fakeTime,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldRevokeMembershipAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patientId = Guid.CreateVersion7();
        var startedAt = _fakeTime.GetUtcNow();
        var membership = CreateFamilyMembership(patientId, requesterUserId, startedAt);

        _fakeTime.Advance(TimeSpan.FromDays(1));
        var revokeTime = _fakeTime.GetUtcNow();

        var command = new RevokeFamilyMemberCommand(membership.Id);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership.PatientId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    membership.PatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        _appointmentRepositoryMock
            .Setup(x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    membership.PatientId,
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        membership.Status.Should().Be(FamilyMembershipStatus.Revoked);
        membership.EndedAt.Should().Be(revokeTime);

        _familyMembershipRepositoryMock.Verify(
            x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.Is<IReadOnlyCollection<Guid>>(keys =>
                        keys.Count == 2
                        && keys.Contains(membership.UserId)
                        && keys.Contains(membership.PatientId)
                    ),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    membership.PatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _appointmentRepositoryMock.Verify(
            x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    membership.PatientId,
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenMembershipDoesNotExist()
    {
        // Arrange
        var command = new RevokeFamilyMemberCommand(Guid.CreateVersion7());

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(FamilyMembership));

        _familyMembershipRepositoryMock.Verify(
            x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetPatientIdByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _appointmentRepositoryMock.Verify(
            x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenPatientIdLookupReturnsNull()
    {
        // Arrange
        var patientId = Guid.CreateVersion7();
        var ownerUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(ownerUserId);

        var membership = CreateFamilyMembership(patientId, ownerUserId, _fakeTime.GetUtcNow());
        var command = new RevokeFamilyMemberCommand(membership.Id);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Guid?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(FamilyMembership));

        _familyMembershipRepositoryMock.Verify(
            x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasActiveSelfMembershipByPatientIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _appointmentRepositoryMock.Verify(
            x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenMembershipDisappearsInsideLock()
    {
        // Arrange
        var ownerUserId = Guid.CreateVersion7();
        var patientId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(ownerUserId);

        var membership = CreateFamilyMembership(patientId, ownerUserId, _fakeTime.GetUtcNow());
        var command = new RevokeFamilyMemberCommand(membership.Id);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership.PatientId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(FamilyMembership));

        _familyMembershipRepositoryMock.Verify(
            x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.Is<IReadOnlyCollection<Guid>>(keys =>
                        keys.Count == 2
                        && keys.Contains(membership.UserId)
                        && keys.Contains(membership.PatientId)
                    ),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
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
        _appointmentRepositoryMock.Verify(
            x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenRequesterIsNotMembershipOwner()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patientId = Guid.CreateVersion7();
        var membership = CreateFamilyMembership(
            patientId,
            Guid.CreateVersion7(),
            _fakeTime.GetUtcNow()
        );

        _fakeTime.Advance(TimeSpan.FromDays(1));

        var command = new RevokeFamilyMemberCommand(membership.Id);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership.PatientId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(patientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(true);

        _appointmentRepositoryMock
            .Setup(x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    patientId,
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.UnauthorizedRemoval);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenPatientHasNoOwnSelfMembership()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patientId = Guid.CreateVersion7();
        var membership = CreateFamilyMembership(patientId, requesterUserId, _fakeTime.GetUtcNow());

        _fakeTime.Advance(TimeSpan.FromDays(1));

        var command = new RevokeFamilyMemberCommand(membership.Id);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership.PatientId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(patientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(false);

        _appointmentRepositoryMock
            .Setup(x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    patientId,
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.CannotRemoveWithoutOwnSelf);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenPatientHasUpcomingAppointmentRequiringGuardianForMinor()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var patientId = Guid.CreateVersion7();
        var membership = CreateFamilyMembership(patientId, requesterUserId, _fakeTime.GetUtcNow());

        _fakeTime.Advance(TimeSpan.FromDays(1));

        var command = new RevokeFamilyMemberCommand(membership.Id);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetPatientIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(membership.PatientId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveSelfMembershipByPatientIdAsync(patientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(true);

        _appointmentRepositoryMock
            .Setup(x =>
                x.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                    patientId,
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.CannotRemoveWithUpcomingAppointments);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static FamilyMembership CreateFamilyMembership(
        Guid patientId,
        Guid ownerUserId,
        DateTimeOffset startedAt
    ) =>
        FamilyMembership.CreateAdultFamilyMember(
            patientId,
            ownerUserId,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            startedAt
        );
}
