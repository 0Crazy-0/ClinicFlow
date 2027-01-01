using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Contexts.FamilyMembershipManagement;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.ChangeAccessLevel;

public sealed class ChangeAccessLevelCommandHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IPatientRepository patientRepository,
    TimeProvider timeProvider,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<ChangeAccessLevelCommand>
{
    /// <inheritdoc />
    public async Task Handle(ChangeAccessLevelCommand request, CancellationToken cancellationToken)
    {
        var membership = await familyMembershipRepository.GetActiveMembershipAsync(
            request.TargetUserId,
            request.PatientId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.PatientId
            );

        var patient = await patientRepository.GetByIdAsync(request.PatientId, cancellationToken)
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Patient),
                request.PatientId
            );

        var requesterIsPatientsSelf = await familyMembershipRepository.HasActiveSelfMembershipAsync(
            currentUser.UserId,
            request.PatientId,
            cancellationToken
        );

        var referenceTime = timeProvider.GetLocalNow();

        var isAuthorized = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(
            new FamilyMembershipManagementAuthorizationContext
            {
                TargetPatient = patient,
                ReferenceTime = referenceTime,
                RequesterUserId = currentUser.UserId,
                TargetUserId = request.TargetUserId,
                RequesterIsPatientsSelf = requesterIsPatientsSelf,
            }
        );

        membership.ChangeAccessLevel(
            request.NewAccessLevel,
            patient.GetAge(DateOnly.FromDateTime(referenceTime.DateTime)),
            isAuthorized
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
