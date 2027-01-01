using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.FamilyMemberships.Commands.LeaveFamilyMembership;

public sealed class LeaveFamilyMembershipCommandHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IPatientRepository patientRepository,
    TimeProvider timeProvider,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<LeaveFamilyMembershipCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        LeaveFamilyMembershipCommand request,
        CancellationToken cancellationToken
    )
    {
        if (
            await familyMembershipRepository.HasSuspendedMembershipAsync(
                currentUser.UserId,
                request.PatientId,
                cancellationToken
            )
        )
            throw new DomainValidationException(DomainErrors.FamilyMembership.Suspended);

        var membership = await familyMembershipRepository.GetActiveMembershipAsync(
            currentUser.UserId,
            request.PatientId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(FamilyMembership),
                request.PatientId
            );

        var referenceTime = timeProvider.GetUtcNow();

        var patient = await patientRepository.GetByIdAsync(request.PatientId, cancellationToken)
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Patient),
                request.PatientId
            );

        var memberAge = patient.GetAge(DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime));

        membership.Leave(memberAge, referenceTime);

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
