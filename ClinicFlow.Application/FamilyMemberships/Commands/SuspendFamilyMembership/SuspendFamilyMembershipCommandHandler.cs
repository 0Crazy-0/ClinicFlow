using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.SuspendFamilyMembership;

/// <summary>
/// Suspends a member's access to a patient, leaving every other membership untouched.
/// </summary>
public sealed class SuspendFamilyMembershipCommandHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IUserRepository userRepository,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork
) : IRequestHandler<SuspendFamilyMembershipCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        SuspendFamilyMembershipCommand request,
        CancellationToken cancellationToken
    )
    {
        // Locks on the member account, the same key used when linking family members and
        // closing the account.
        var memberUserId = await familyMembershipRepository.GetUserIdByIdAsync(
            request.MembershipId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.MembershipId
            );

        await unitOfWork.ExecuteWithLockAsync(
            memberUserId,
            async cancellationToken =>
            {
                var membership = await familyMembershipRepository.GetByIdAsync(
                    request.MembershipId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(FamilyMembership),
                        request.MembershipId
                    );

                var initiator = await userRepository.GetByIdAsync(
                    request.InitiatorUserId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(User),
                        request.InitiatorUserId
                    );

                membership.Suspend(
                    request.InitiatorUserId,
                    initiator.Role,
                    request.Reason,
                    timeProvider.GetUtcNow()
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
