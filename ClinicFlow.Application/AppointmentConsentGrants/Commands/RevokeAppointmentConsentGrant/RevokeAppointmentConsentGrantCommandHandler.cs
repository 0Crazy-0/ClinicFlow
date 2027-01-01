using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.AppointmentConsentGrants.Commands.RevokeAppointmentConsentGrant;

public sealed class RevokeAppointmentConsentGrantCommandHandler(
    TimeProvider timeProvider,
    IAppointmentConsentGrantRepository consentGrantRepository,
    IFamilyMembershipRepository familyMembershipRepository,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<RevokeAppointmentConsentGrantCommand>
{
    public async Task Handle(
        RevokeAppointmentConsentGrantCommand request,
        CancellationToken cancellationToken
    )
    {
        var patientId = await consentGrantRepository.GetPatientIdByIdAsync(
            request.ConsentGrantId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(AppointmentConsentGrant),
                request.ConsentGrantId
            );

        await unitOfWork.ExecuteWithLockAsync(
            patientId,
            async cancellationToken =>
            {
                var grant = await consentGrantRepository.GetByIdAsync(
                    request.ConsentGrantId,
                    cancellationToken
                )
                    ?? throw new EntityNotFoundException(
                        DomainErrors.General.NotFound,
                        nameof(AppointmentConsentGrant),
                        request.ConsentGrantId
                    );

                var requesterIsAuthorized =
                    await familyMembershipRepository.HasActiveSelfMembershipAsync(
                        currentUser.UserId,
                        grant.PatientId,
                        cancellationToken
                    );

                grant.Revoke(requesterIsAuthorized, timeProvider.GetUtcNow());

                await unitOfWork.SaveChangesAsync(cancellationToken);
            },
            cancellationToken
        );
    }
}
