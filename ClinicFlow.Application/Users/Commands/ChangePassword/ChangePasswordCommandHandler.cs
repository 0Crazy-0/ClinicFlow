using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Interfaces.Services;
using MediatR;

namespace ClinicFlow.Application.Users.Commands.ChangePassword;

public sealed class ChangePasswordCommandHandler(
    IUserRepository userRepository,
    IPasswordHasherService passwordHasherService,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<ChangePasswordCommand>
{
    /// <inheritdoc />
    public async Task Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await userRepository.GetByIdAsync(currentUser.UserId, cancellationToken)
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(User),
                currentUser.UserId
            );

        if (user.PasswordHash is null)
            throw new BusinessRuleValidationException(DomainErrors.User.InvalidCredentials);

        var isCurrentValid = passwordHasherService.Verify(
            request.CurrentPassword,
            user.PasswordHash
        );

        if (!isCurrentValid)
            throw new BusinessRuleValidationException(DomainErrors.User.InvalidCredentials);

        var newHash = passwordHasherService.Hash(request.NewPassword);

        user.ChangePassword(newHash);

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
