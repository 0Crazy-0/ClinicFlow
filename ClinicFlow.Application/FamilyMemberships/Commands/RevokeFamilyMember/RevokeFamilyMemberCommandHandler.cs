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
        var target = await familyMembershipRepository.GetByIdAsync(
            request.MembershipId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.MembershipId
            );

        await unitOfWork.ExecuteWithLockAsync(
            target.PatientId,
            async cancellationToken =>
            {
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
