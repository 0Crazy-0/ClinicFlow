using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.RevokeFamilyMember;

public sealed class RevokeFamilyMemberCommandHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IAppointmentRepository appointmentRepository,
    TimeProvider timeProvider,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<RevokeFamilyMemberCommand>
{
    /// <inheritdoc />
    public async Task Handle(RevokeFamilyMemberCommand request, CancellationToken cancellationToken)
    {
        var memberUserId = await familyMembershipRepository.GetUserIdByIdAsync(
            request.MembershipId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.MembershipId
            );

        var patientId = await familyMembershipRepository.GetPatientIdByIdAsync(
            request.MembershipId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.MembershipId
            );

        // Locks on both the member account and the patient so revocation serializes against
        // account-level flows (suspend, reactivate, deactivate, link) and patient-level flows
        // (scheduling appointments requiring a guardian, portal account provisioning).
        await unitOfWork.ExecuteWithLockAsync(
            [memberUserId, patientId],
            async cancellationToken =>
            {
                // The membership is loaded inside the lock attempt because the unit of work
                // detaches tracked entities before replaying a retried attempt. Mutating an instance
                // captured here would persist nothing when the execution strategy retries.
                var target = await familyMembershipRepository.GetByIdAsync(
                    request.MembershipId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(FamilyMembership),
                        request.MembershipId
                    );

                var patientHasOwnSelfMembership =
                    await familyMembershipRepository.HasActiveSelfMembershipByPatientIdAsync(
                        target.PatientId,
                        cancellationToken
                    );

                var hasUpcomingAppointmentRequiringGuardianForMinor =
                    await appointmentRepository.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
                        target.PatientId,
                        timeProvider.GetLocalNow().DateTime,
                        cancellationToken
                    );

                target.Revoke(
                    currentUser.UserId,
                    patientHasOwnSelfMembership,
                    hasUpcomingAppointmentRequiringGuardianForMinor,
                    timeProvider.GetUtcNow()
                );

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
