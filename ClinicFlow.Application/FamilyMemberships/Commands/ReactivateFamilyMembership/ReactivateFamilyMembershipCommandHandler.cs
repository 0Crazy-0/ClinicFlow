using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.ReactivateFamilyMembership;

/// <summary>
/// Restores a suspended family membership to Active status.
/// </summary>
public sealed class ReactivateFamilyMembershipCommandHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IUserRepository userRepository,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork
) : IRequestHandler<ReactivateFamilyMembershipCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        ReactivateFamilyMembershipCommand request,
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

                var memberHasActiveSelfMembership =
                    await familyMembershipRepository.HasActiveSelfMembershipByUserIdAsync(
                        membership.UserId,
                        cancellationToken
                    );

                var activeFamilyMemberCount =
                    await familyMembershipRepository.CountActiveFamilyMembersAsync(
                        membership.UserId,
                        cancellationToken
                    );

                membership.Reactivate(
                    request.InitiatorUserId,
                    initiator.Role,
                    memberHasActiveSelfMembership,
                    activeFamilyMemberCount,
                    timeProvider.GetUtcNow()
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
