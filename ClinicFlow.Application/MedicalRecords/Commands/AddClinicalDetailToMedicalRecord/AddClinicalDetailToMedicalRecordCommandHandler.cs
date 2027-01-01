using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Contexts.MedicalEncounter;
using MediatR;

namespace ClinicFlow.Application.MedicalRecords.Commands.AddClinicalDetailToMedicalRecord;

public sealed class AddClinicalDetailToMedicalRecordCommandHandler(
    IMedicalRecordRepository medicalRecordRepository,
    IClinicalFormTemplateRepository templateRepository,
    IDoctorRepository doctorRepository,
    MedicalEncounterService medicalEncounterService,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork
) : IRequestHandler<AddClinicalDetailToMedicalRecordCommand>
{
    /// <inheritdoc />
    public async Task Handle(
        AddClinicalDetailToMedicalRecordCommand request,
        CancellationToken cancellationToken
    )
    {
        var record = await medicalRecordRepository.GetByIdAsync(
            request.MedicalRecordId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(MedicalRecord),
                request.MedicalRecordId
            );

        var template = await templateRepository.GetByCodeAsync(
            request.TemplateCode,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(ClinicalFormTemplate),
                request.TemplateCode
            );

        var initiatorDoctor = await doctorRepository.GetByUserIdAsync(
            currentUser.UserId,
            cancellationToken
        )
            ?? throw new EntityNotFoundException(
                DomainErrors.General.NotFound,
                nameof(Doctor),
                currentUser.UserId
            );

        var detail = DynamicClinicalDetail.Create(request.TemplateCode, request.JsonDataPayload);

        medicalEncounterService.AppendClinicalDetail(
            record,
            detail,
            new ClinicalDetailContext { InitiatorDoctor = initiatorDoctor, Template = template }
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
