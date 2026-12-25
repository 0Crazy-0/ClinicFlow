using AwesomeAssertions;
using ClinicFlow.Application.FamilyMemberships.Commands.SuspendFamilyMembership;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.FamilyMemberships.Commands.SuspendFamilyMembership;

public class SuspendFamilyMembershipCommandHandlerTests
{
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly SuspendFamilyMembershipCommandHandler _sut;

    public SuspendFamilyMembershipCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    Guid _,
                    Func<CancellationToken, Task> operation,
                    CancellationToken cancellationToken
                ) => operation(cancellationToken)
            );

        _sut = new SuspendFamilyMembershipCommandHandler(
            _familyMembershipRepositoryMock.Object,
            _userRepositoryMock.Object,
            _fakeTime,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldSuspendMembershipAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var membership = CreateMembership();
        var initiator = CreateAdminUser();
        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            initiator.Id,
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiator);

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        membership.Status.Should().Be(FamilyMembershipStatus.Suspended);
        membership.SuspendedAt.Should().Be(_fakeTime.GetUtcNow());
        membership.SuspendedByUserId.Should().Be(command.InitiatorUserId);
        membership.SuspensionReason.Should().Be(command.Reason);

        _familyMembershipRepositoryMock.Verify(
            x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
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
        var command = new SuspendFamilyMembershipCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Court order"
        );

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
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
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
        var membership = CreateMembership();
        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            Guid.CreateVersion7(),
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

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
            x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenInitiatorDoesNotExist()
    {
        // Arrange
        var membership = CreateMembership();
        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            Guid.CreateVersion7(),
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(User));

        _familyMembershipRepositoryMock.Verify(
            x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _userRepositoryMock.Verify(
            x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenInitiatorIsNotAuthorized()
    {
        // Arrange
        var membership = CreateMembership();
        var initiator = User.CreatePending(
            EmailAddress.Create("patient@clinic.com"),
            PhoneNumber.Create("555-1234")
        );

        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            initiator.Id,
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiator);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.UnauthorizedSuspensionChange);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenMembershipIsSelf()
    {
        // Arrange
        var membership = FamilyMembership.CreateSelf(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            _fakeTime.GetUtcNow()
        );
        var initiator = CreateAdminUser();
        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            initiator.Id,
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiator);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.CannotSuspendSelf);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenMembershipIsAlreadySuspended()
    {
        // Arrange
        var membership = CreateMembership();
        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow()
        );

        var initiator = CreateAdminUser();
        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            initiator.Id,
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiator);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.Suspended);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenMembershipIsAlreadyTerminated()
    {
        // Arrange
        var membership = CreateMembership();

        membership.Leave(FamilyMembership.MinimumAgeToLeave, _fakeTime.GetUtcNow().AddDays(1));

        var initiator = CreateAdminUser();
        var command = new SuspendFamilyMembershipCommand(
            membership.Id,
            initiator.Id,
            "Court order"
        );

        _familyMembershipRepositoryMock
            .Setup(x => x.GetUserIdByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership.UserId);

        _familyMembershipRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MembershipId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(membership);

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.InitiatorUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiator);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.AlreadyTerminated);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    membership.UserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private FamilyMembership CreateMembership() =>
        FamilyMembership.CreateAdultFamilyMember(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

    private User CreateAdminUser() =>
        User.Create(
            EmailAddress.Create("CozyGlow@clinic.com"),
            "hashedpassword123",
            PhoneNumber.Create("555-1234"),
            UserRole.Admin,
            _fakeTime.GetUtcNow()
        );
}
