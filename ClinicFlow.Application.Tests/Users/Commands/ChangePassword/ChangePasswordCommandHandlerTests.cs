using AwesomeAssertions;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Users.Commands.ChangePassword;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Interfaces.Services;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Users.Commands.ChangePassword;

public class ChangePasswordCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IPasswordHasherService> _passwordHasherServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly ChangePasswordCommandHandler _sut;

    public ChangePasswordCommandHandlerTests()
    {
        _sut = new ChangePasswordCommandHandler(
            _userRepositoryMock.Object,
            _passwordHasherServiceMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldChangePassword_WhenCurrentPasswordIsValid()
    {
        // Arrange
        var user = CreateUser();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(user.Id);

        var command = new ChangePasswordCommand("currentpassword", "newpassword123");

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherServiceMock
            .Setup(x => x.Verify(command.CurrentPassword, user.PasswordHash!))
            .Returns(true);

        _passwordHasherServiceMock
            .Setup(x => x.Hash(command.NewPassword))
            .Returns("new_hashed_password");

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        user.PasswordHash.Should().Be("new_hashed_password");
    }

    [Fact]
    public async Task Handle_ShouldThrowInvalidCredentials_WhenUserIsPending()
    {
        // Arrange
        var user = User.CreatePending(
            EmailAddress.Create("pending@clinic.com"),
            PhoneNumber.Create("555-1234")
        );

        _currentUserServiceMock.Setup(x => x.UserId).Returns(user.Id);

        var command = new ChangePasswordCommand("currentpassword", "newpassword123");

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.User.InvalidCredentials);

        _passwordHasherServiceMock.Verify(
            x => x.Verify(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowInvalidCredentials_WhenCurrentPasswordIsWrong()
    {
        // Arrange
        var user = CreateUser();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(user.Id);

        var command = new ChangePasswordCommand("currentpassword", "newpassword123");

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherServiceMock
            .Setup(x => x.Verify(command.CurrentPassword, user.PasswordHash!))
            .Returns(false);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.User.InvalidCredentials);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFound_WhenUserDoesNotExist()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new ChangePasswordCommand("currentpassword", "newpassword123");

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(requesterUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(User));

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private User CreateUser()
    {
        var user = User.CreatePending(
            EmailAddress.Create("test@clinic.com"),
            PhoneNumber.Create("555-1234")
        );

        user.Activate("hashedpassword123", _fakeTime.GetLocalNow().DateTime);

        return user;
    }
}
