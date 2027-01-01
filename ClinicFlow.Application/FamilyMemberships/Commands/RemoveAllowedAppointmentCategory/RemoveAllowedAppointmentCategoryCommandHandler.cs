using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Contexts.FamilyMembershipManagement;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.RemoveAllowedAppointmentCategory;

public sealed class RemoveAllowedAppointmentCategoryCommandHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IPatientRepository patientRepository,
    TimeProvider timeProvider,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<RemoveAllowedAppointmentCategoryCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        RemoveAllowedAppointmentCategoryCommand request,
        CancellationToken cancellationToken
    )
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

        var isAuthorized = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(
            new FamilyMembershipManagementAuthorizationContext
            {
                TargetPatient = patient,
                ReferenceTime = timeProvider.GetLocalNow(),
                RequesterUserId = currentUser.UserId,
                TargetUserId = request.TargetUserId,
                RequesterIsPatientsSelf = requesterIsPatientsSelf,
            }
        );

        membership.RemoveAllowedAppointmentCategory(request.Category, isAuthorized);

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
