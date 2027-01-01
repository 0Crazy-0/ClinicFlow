using AwesomeAssertions;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.MedicalRecords.Commands.AddClinicalDetailToMedicalRecord;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Policies;
using ClinicFlow.Domain.ValueObjects;
using Moq;

namespace ClinicFlow.Application.Tests.MedicalRecords.Commands.AddClinicalDetailToMedicalRecord;

public class AddClinicalDetailToMedicalRecordCommandHandlerTests
{
    private readonly Mock<IMedicalRecordRepository> _medicalRecordRepositoryMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IClinicalFormTemplateRepository> _templateRepositoryMock;
    private readonly Mock<IJsonSchemaValidator> _jsonValidatorMock;
    private readonly MedicalEncounterService _medicalEncounterService;
    private readonly Mock<IDoctorRepository> _doctorRepositoryMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly AddClinicalDetailToMedicalRecordCommandHandler _sut;

    public AddClinicalDetailToMedicalRecordCommandHandlerTests()
    {
        _medicalRecordRepositoryMock = new Mock<IMedicalRecordRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _templateRepositoryMock = new Mock<IClinicalFormTemplateRepository>();
        _jsonValidatorMock = new Mock<IJsonSchemaValidator>();

        _medicalEncounterService = new MedicalEncounterService(
            new MetadataFormValidationPolicy(_jsonValidatorMock.Object),
            _jsonValidatorMock.Object
        );

        _sut = new AddClinicalDetailToMedicalRecordCommandHandler(
            _medicalRecordRepositoryMock.Object,
            _templateRepositoryMock.Object,
            _doctorRepositoryMock.Object,
            _medicalEncounterService,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_GivenValidRequest_AddsDetailAndSaves()
    {
        // Arrange
        var medicalRecordId = Guid.CreateVersion7();
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var request = new AddClinicalDetailToMedicalRecordCommand(
            medicalRecordId,
            "lab-results",
            """{"glucose": 90}"""
        );

        var doctor = Doctor.Create(
            requesterUserId,
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("RM-12345"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room A", 1)
        );

        var record = MedicalRecord.Create(
            Guid.CreateVersion7(),
            doctor.Id,
            Guid.CreateVersion7(),
            "Checkup",
            null,
            null
        );

        var template = ClinicalFormTemplate.Create("lab-results", "Test Form", "Description", "{}");

        _doctorRepositoryMock
            .Setup(x => x.GetByUserIdAsync(requesterUserId, TestContext.Current.CancellationToken))
            .ReturnsAsync(doctor);

        _medicalRecordRepositoryMock
            .Setup(x => x.GetByIdAsync(medicalRecordId, TestContext.Current.CancellationToken))
            .ReturnsAsync(record);

        _templateRepositoryMock
            .Setup(x => x.GetByCodeAsync(template.Code, TestContext.Current.CancellationToken))
            .ReturnsAsync(template);

        // Act
        await _sut.Handle(request, TestContext.Current.CancellationToken);

        // Assert
        record
            .ClinicalDetails.Should()
            .ContainSingle(d =>
                d.TemplateCode == "lab-results" && d.JsonDataPayload == """{"glucose": 90}"""
            );

        _unitOfWorkMock.Verify(
            x => x.SaveChangesAsync(TestContext.Current.CancellationToken),
            Times.Once
        );
    }

    [Fact]
    public async Task Handle_GivenInvalidMedicalRecordId_ThrowsEntityNotFoundException()
    {
        // Arrange
        var medicalRecordId = Guid.CreateVersion7();
        var request = new AddClinicalDetailToMedicalRecordCommand(
            medicalRecordId,
            "lab-results",
            "{}"
        );

        _medicalRecordRepositoryMock
            .Setup(x => x.GetByIdAsync(medicalRecordId, TestContext.Current.CancellationToken))
            .ReturnsAsync((MedicalRecord?)null);

        // Act
        var act = async () => await _sut.Handle(request, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(MedicalRecord));
        _templateRepositoryMock.Verify(
            x => x.GetByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never
        );

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GivenInvalidTemplateCode_ThrowsEntityNotFoundException()
    {
        // Arrange
        var medicalRecordId = Guid.CreateVersion7();
        var request = new AddClinicalDetailToMedicalRecordCommand(
            medicalRecordId,
            "invalid-code",
            "{}"
        );

        var record = MedicalRecord.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Checkup",
            null,
            null
        );

        _medicalRecordRepositoryMock
            .Setup(x => x.GetByIdAsync(medicalRecordId, TestContext.Current.CancellationToken))
            .ReturnsAsync(record);

        _templateRepositoryMock
            .Setup(x =>
                x.GetByCodeAsync(request.TemplateCode, TestContext.Current.CancellationToken)
            )
            .ReturnsAsync((ClinicalFormTemplate?)null);

        // Act
        var act = async () => await _sut.Handle(request, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(ClinicalFormTemplate));

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GivenInvalidInitiatorDoctor_ThrowsEntityNotFoundException()
    {
        // Arrange
        var medicalRecordId = Guid.CreateVersion7();
        var requesterUserId = Guid.CreateVersion7();
        var request = new AddClinicalDetailToMedicalRecordCommand(
            medicalRecordId,
            "lab-results",
            "{}"
        );

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var record = MedicalRecord.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Checkup",
            null,
            null
        );

        var template = ClinicalFormTemplate.Create("lab-results", "Test Form", "Description", "{}");

        _medicalRecordRepositoryMock
            .Setup(x => x.GetByIdAsync(medicalRecordId, TestContext.Current.CancellationToken))
            .ReturnsAsync(record);

        _templateRepositoryMock
            .Setup(x =>
                x.GetByCodeAsync(request.TemplateCode, TestContext.Current.CancellationToken)
            )
            .ReturnsAsync(template);

        _doctorRepositoryMock
            .Setup(x => x.GetByUserIdAsync(requesterUserId, TestContext.Current.CancellationToken))
            .ReturnsAsync((Doctor?)null);

        // Act
        var act = async () => await _sut.Handle(request, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Doctor));

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
