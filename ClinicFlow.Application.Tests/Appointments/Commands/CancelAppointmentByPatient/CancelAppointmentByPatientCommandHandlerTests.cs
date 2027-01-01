using AwesomeAssertions;
using ClinicFlow.Application.Appointments.Commands.CancelAppointmentByPatient;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Tests.Shared;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Appointments;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Appointments.Commands.CancelAppointmentByPatient;

public class CancelAppointmentByPatientCommandHandlerTests
{
    private readonly Mock<IAppointmentRepository> _appointmentRepositoryMock = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IAppointmentTypeDefinitionRepository> _appointmentTypeRepositoryMock =
        new();
    private readonly Mock<IMedicalSpecialtyRepository> _specialtyRepositoryMock = new();
    private readonly Mock<IDoctorRepository> _doctorRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IAppointmentConsentGrantRepository> _appointmentConsentGrantRepositoryMock =
        new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly CancelAppointmentByPatientCommandHandler _sut;

    public CancelAppointmentByPatientCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    Guid _,
                    Func<CancellationToken, Task> operation,
                    CancellationToken cancellationToken
                ) => operation(cancellationToken)
            );

        _sut = new CancelAppointmentByPatientCommandHandler(
            _fakeTime,
            _appointmentRepositoryMock.Object,
            _patientRepositoryMock.Object,
            _appointmentTypeRepositoryMock.Object,
            _specialtyRepositoryMock.Object,
            _doctorRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _appointmentConsentGrantRepositoryMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldSucceed_WhenValidRequest()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        var patientId = Guid.CreateVersion7();
        var doctorId = Guid.CreateVersion7();
        var specialtyId = Guid.CreateVersion7();
        var typeId = Guid.CreateVersion7();
        var appointment = CreateAppointment(patientId, doctorId, typeId);
        var patient = CreatePatient(patientId);
        var typeDef = CreateAppointmentType();
        var doctor = CreateDoctor(requesterUserId, specialtyId);
        var specialty = MedicalSpecialty.Create("Test Specialty", "Test Description", 30, 24);
        var membership = FamilyMembership.CreateSelf(
            patientId,
            requesterUserId,
            _fakeTime.GetUtcNow().UtcDateTime
        );

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(patientId);
        _appointmentRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointment);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    patientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(membership);
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(typeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(typeDef);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(doctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _specialtyRepositoryMock
            .Setup(r => r.GetByIdAsync(specialtyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(specialty);

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(
            u =>
                u.ExecuteWithLockAsync(
                    patientId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        appointment.Status.Should().Be(AppointmentStatus.Cancelled);
        appointment.CancellationReason.Should().Be(command.Reason);
        appointment.CancelledByUserId.Should().Be(requesterUserId);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenAppointmentNotFound()
    {
        // Arrange
        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Guid?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Appointment));

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowAppointmentCancellationUnauthorizedException_WhenInitiatorMembershipNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        var patientId = Guid.CreateVersion7();
        var doctorId = Guid.CreateVersion7();
        var typeId = Guid.CreateVersion7();
        var appointment = CreateAppointment(patientId, doctorId, typeId);

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(patientId);
        _appointmentRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointment);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    patientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<AppointmentCancellationUnauthorizedException>()
            .WithMessage(DomainErrors.Appointment.UnauthorizedCancellation);

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenPatientNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        var patientId = Guid.CreateVersion7();
        var doctorId = Guid.CreateVersion7();
        var typeId = Guid.CreateVersion7();
        var appointment = CreateAppointment(patientId, doctorId, typeId);
        var membership = FamilyMembership.CreateSelf(
            patientId,
            requesterUserId,
            _fakeTime.GetUtcNow().UtcDateTime
        );

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(patientId);
        _appointmentRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointment);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    patientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(membership);
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Patient?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Patient));

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenAppointmentTypeNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        var patientId = Guid.CreateVersion7();
        var doctorId = Guid.CreateVersion7();
        var typeId = Guid.CreateVersion7();
        var appointment = CreateAppointment(patientId, doctorId, typeId);
        var patient = CreatePatient(patientId);
        var membership = FamilyMembership.CreateSelf(
            patientId,
            requesterUserId,
            _fakeTime.GetUtcNow().UtcDateTime
        );

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(patientId);
        _appointmentRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointment);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    patientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(membership);
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(typeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AppointmentTypeDefinition?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(AppointmentTypeDefinition));

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenDoctorNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        var patientId = Guid.CreateVersion7();
        var doctorId = Guid.CreateVersion7();
        var typeId = Guid.CreateVersion7();
        var appointment = CreateAppointment(patientId, doctorId, typeId);
        var patient = CreatePatient(patientId);
        var typeDef = CreateAppointmentType();
        var membership = FamilyMembership.CreateSelf(
            patientId,
            requesterUserId,
            _fakeTime.GetUtcNow().UtcDateTime
        );

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(patientId);
        _appointmentRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointment);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    patientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(membership);
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(typeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(typeDef);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(doctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Doctor?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Doctor));

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenSpecialtyNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new CancelAppointmentByPatientCommand(Guid.CreateVersion7(), "Reason");

        var patientId = Guid.CreateVersion7();
        var doctorId = Guid.CreateVersion7();
        var specialtyId = Guid.CreateVersion7();
        var typeId = Guid.CreateVersion7();
        var appointment = CreateAppointment(patientId, doctorId, typeId);
        var patient = CreatePatient(patientId);
        var typeDef = CreateAppointmentType();
        var doctor = CreateDoctor(requesterUserId, specialtyId);
        var membership = FamilyMembership.CreateSelf(
            patientId,
            requesterUserId,
            _fakeTime.GetUtcNow().UtcDateTime
        );

        _appointmentRepositoryMock
            .Setup(r =>
                r.GetPatientIdByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(patientId);
        _appointmentRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointment);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    patientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(membership);
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(patient);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(typeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(typeDef);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(doctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _specialtyRepositoryMock
            .Setup(r => r.GetByIdAsync(specialtyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((MedicalSpecialty?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(MedicalSpecialty));

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private Appointment CreateAppointment(Guid patientId, Guid doctorId, Guid typeId) =>
        Appointment.Schedule(
            patientId,
            doctorId,
            typeId,
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(2)),
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            Guid.CreateVersion7()
        );

    private Patient CreatePatient(Guid id)
    {
        var patient = Patient.CreateProfile(
            PersonName.Create("Test", null, "Test"),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddYears(-30)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            _fakeTime.GetUtcNow().UtcDateTime
        );

        patient.SetId(id);

        return patient;
    }

    private static AppointmentTypeDefinition CreateAppointmentType() =>
        AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30)
        );

    private static Doctor CreateDoctor(Guid userId, Guid specialtyId) =>
        Doctor.Create(
            userId,
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("1234567"),
            specialtyId,
            "555-1234",
            ConsultationRoom.Create(1, "Room A", 1)
        );
}
