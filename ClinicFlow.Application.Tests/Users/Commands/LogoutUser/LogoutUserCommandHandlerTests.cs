using AwesomeAssertions;
using ClinicFlow.Application.Users.Commands.LogoutUser;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.ValueObjects;
using Moq;

namespace ClinicFlow.Application.Tests.Users.Commands.LogoutUser;

public class LogoutUserCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly LogoutUserCommandHandler _sut;

    public LogoutUserCommandHandlerTests()
    {
        _sut = new LogoutUserCommandHandler(_userRepositoryMock.Object, _unitOfWorkMock.Object);
    }

    [Fact]
    public async Task Handle_ShouldRevokeSessions_WhenValidCommand()
    {
        // Arrange
        var user = User.CreatePending(
            EmailAddress.Create("test@clinic.com"),
            PhoneNumber.Create("555-1234")
        );
        var command = new LogoutUserCommand(Guid.CreateVersion7());

        _userRepositoryMock
            .Setup(x => x.GetByIdAsync(command.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        user.SessionVersion.Should().Be(1);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
