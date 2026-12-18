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
    IUnitOfWork unitOfWork
) : IRequestHandler<RevokeFamilyMemberCommand>
{
    /// <inheritdoc />
    public async Task Handle(RevokeFamilyMemberCommand request, CancellationToken cancellationToken)
    {
        // The membership is loaded again inside the lock attempt because the unit of work
        // detaches tracked entities before replaying a retried attempt. Mutating an instance
        // captured here would persist nothing when the execution strategy retries.
        var patientId = (
            await familyMembershipRepository.GetByIdAsync(request.MembershipId, cancellationToken)
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.MembershipId
            )
        ).PatientId;

        await unitOfWork.ExecuteWithLockAsync(
            patientId,
            async cancellationToken =>
            {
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
                    request.RequesterUserId,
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
