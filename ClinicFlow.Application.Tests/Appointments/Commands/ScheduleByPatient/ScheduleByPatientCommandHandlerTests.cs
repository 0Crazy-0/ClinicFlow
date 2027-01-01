using AwesomeAssertions;
using ClinicFlow.Application.Appointments.Commands.ScheduleByPatient;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Application.Tests.Shared;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Exceptions.Appointments;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.Appointments.Commands.ScheduleByPatient;

public class ScheduleByPatientCommandHandlerTests
{
    private readonly Mock<IPatientPenaltyRepository> _penaltyRepositoryMock = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IAppointmentTypeDefinitionRepository> _appointmentTypeRepositoryMock =
        new();
    private readonly Mock<IDoctorRepository> _doctorRepositoryMock = new();
    private readonly Mock<IScheduleRepository> _scheduleRepositoryMock = new();
    private readonly Mock<IAppointmentRepository> _appointmentRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly ScheduleByPatientCommandHandler _sut;

    public ScheduleByPatientCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (
                    Guid _,
                    Func<CancellationToken, Task<Guid>> operation,
                    CancellationToken cancellationToken
                ) => operation(cancellationToken)
            );

        _sut = new ScheduleByPatientCommandHandler(
            _penaltyRepositoryMock.Object,
            _patientRepositoryMock.Object,
            _doctorRepositoryMock.Object,
            _appointmentTypeRepositoryMock.Object,
            _scheduleRepositoryMock.Object,
            _appointmentRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _fakeTime,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldCreateAppointment_WhenValidRequest()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1));
        var startTime = new TimeOnly(10, 0);
        var endTime = new TimeOnly(11, 0);
        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            scheduledDate,
            startTime,
            endTime,
            "Patient schedule notes"
        );

        var targetPatient = CreateTargetPatient();
        var appointmentType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30),
            AgeEligibilityPolicy.Create(0, 100, false)
        );

        var schedule = Schedule.Create(
            command.DoctorId,
            scheduledDate.DayOfWeek,
            TimeRange.Create(startTime, endTime)
        );

        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-123"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);
        doctor.SetId(command.DoctorId);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointmentType);
        _penaltyRepositoryMock
            .Setup(r =>
                r.GetHistoryByPatientIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([]);
        _scheduleRepositoryMock
            .Setup(r =>
                r.GetActiveByDoctorAndDayAsync(
                    command.DoctorId,
                    scheduledDate.DayOfWeek,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(schedule);
        _appointmentRepositoryMock
            .Setup(r =>
                r.HasConflictAsync(
                    command.DoctorId,
                    scheduledDate,
                    It.IsAny<TimeRange>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    command.TargetPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                FamilyMembership.CreateSelf(
                    command.TargetPatientId,
                    requesterUserId,
                    _fakeTime.GetUtcNow().UtcDateTime
                )
            );

        Appointment? capturedAppointment = null;
        _appointmentRepositoryMock
            .Setup(r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()))
            .Callback<Appointment, CancellationToken>((a, _) => capturedAppointment = a);

        // Act
        var result = await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        result.Should().NotBeEmpty();
        capturedAppointment.Should().NotBeNull();
        capturedAppointment.DoctorId.Should().Be(command.DoctorId);
        capturedAppointment.PatientId.Should().Be(targetPatient.Id);
        capturedAppointment.AppointmentTypeId.Should().Be(appointmentType.Id);
        capturedAppointment.ScheduledDate.Should().Be(scheduledDate);
        capturedAppointment.PatientNotes.Should().Be(command.PatientNotes);
        capturedAppointment.ScheduledByUserId.Should().Be(requesterUserId);
    }

    [Fact]
    public async Task Handle_ShouldCallRepositoryCreateAndSaveChanges_WhenValidRequest()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1));
        var startTime = new TimeOnly(10, 0);
        var endTime = new TimeOnly(11, 0);
        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            scheduledDate,
            startTime,
            endTime
        );

        var targetPatient = CreateTargetPatient();
        var appointmentType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30),
            AgeEligibilityPolicy.Create(0, 100, false)
        );

        var schedule = Schedule.Create(
            command.DoctorId,
            scheduledDate.DayOfWeek,
            TimeRange.Create(startTime, endTime)
        );

        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-123"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);
        doctor.SetId(command.DoctorId);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointmentType);
        _penaltyRepositoryMock
            .Setup(r =>
                r.GetHistoryByPatientIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([]);
        _scheduleRepositoryMock
            .Setup(r =>
                r.GetActiveByDoctorAndDayAsync(
                    command.DoctorId,
                    scheduledDate.DayOfWeek,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(schedule);
        _appointmentRepositoryMock
            .Setup(r =>
                r.HasConflictAsync(
                    command.DoctorId,
                    scheduledDate,
                    It.IsAny<TimeRange>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    command.TargetPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                FamilyMembership.CreateSelf(
                    command.TargetPatientId,
                    requesterUserId,
                    _fakeTime.GetUtcNow().UtcDateTime
                )
            );

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    command.TargetPatientId,
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenPatientNotFound()
    {
        // Arrange
        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1)),
            new TimeOnly(10, 0),
            new TimeOnly(11, 0)
        );
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Patient?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Patient));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenDoctorNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1)),
            new TimeOnly(10, 0),
            new TimeOnly(11, 0)
        );

        var targetPatient = CreateTargetPatient();
        var initiatorPatient = CreateTargetPatient();

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);

        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveSelfMembershipByUserIdAsync(
                    requesterUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                FamilyMembership.CreateSelf(
                    initiatorPatient.Id,
                    requesterUserId,
                    _fakeTime.GetUtcNow().UtcDateTime
                )
            );
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(initiatorPatient.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiatorPatient);

        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Doctor?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Doctor));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenAppointmentTypeNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1)),
            new TimeOnly(10, 0),
            new TimeOnly(11, 0)
        );

        var targetPatient = CreateTargetPatient();
        var initiatorPatient = CreateTargetPatient();
        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-123"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);

        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveSelfMembershipByUserIdAsync(
                    requesterUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                FamilyMembership.CreateSelf(
                    initiatorPatient.Id,
                    requesterUserId,
                    _fakeTime.GetUtcNow().UtcDateTime
                )
            );
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(initiatorPatient.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiatorPatient);

        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);

        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AppointmentTypeDefinition?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(AppointmentTypeDefinition));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenScheduleNotFound()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1));
        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            scheduledDate,
            new TimeOnly(10, 0),
            new TimeOnly(11, 0)
        );

        var targetPatient = CreateTargetPatient();
        var initiatorPatient = CreateTargetPatient();
        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-123"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );
        var appointmentType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30),
            null
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveSelfMembershipByUserIdAsync(
                    requesterUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                FamilyMembership.CreateSelf(
                    initiatorPatient.Id,
                    requesterUserId,
                    _fakeTime.GetUtcNow().UtcDateTime
                )
            );
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(initiatorPatient.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiatorPatient);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointmentType);
        _scheduleRepositoryMock
            .Setup(r =>
                r.GetActiveByDoctorAndDayAsync(
                    command.DoctorId,
                    scheduledDate.DayOfWeek,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((Schedule?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Schedule));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowAppointmentDuplicateException_WhenDuplicateExists()
    {
        // Arrange
        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1)),
            new TimeOnly(10),
            new TimeOnly(11)
        );

        var targetPatient = CreateTargetPatient();
        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-123"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );
        var appointmentType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30),
            null
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);
        doctor.SetId(command.DoctorId);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointmentType);
        _penaltyRepositoryMock
            .Setup(r =>
                r.GetHistoryByPatientIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([]);
        _scheduleRepositoryMock
            .Setup(r =>
                r.GetActiveByDoctorAndDayAsync(
                    command.DoctorId,
                    command.ScheduledDate.DayOfWeek,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                Schedule.Create(
                    command.DoctorId,
                    command.ScheduledDate.DayOfWeek,
                    TimeRange.Create(command.StartTime, command.EndTime)
                )
            );
        _appointmentRepositoryMock
            .Setup(r =>
                r.HasActiveAppointmentForPatientAsync(
                    command.TargetPatientId,
                    appointmentType.Id,
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<AppointmentDuplicateException>()
            .WithMessage(DomainErrors.Appointment.Duplicate);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowAppointmentConflictException_WhenConflictExists()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1)),
            new TimeOnly(10, 0),
            new TimeOnly(11, 0)
        );

        var targetPatient = CreateTargetPatient();
        var initiatorPatient = CreateTargetPatient();
        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-123"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );
        var appointmentType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30),
            null
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);
        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveSelfMembershipByUserIdAsync(
                    requesterUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                FamilyMembership.CreateSelf(
                    initiatorPatient.Id,
                    requesterUserId,
                    _fakeTime.GetUtcNow().UtcDateTime
                )
            );
        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(initiatorPatient.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(initiatorPatient);
        doctor.SetId(command.DoctorId);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointmentType);
        _appointmentRepositoryMock
            .Setup(r =>
                r.HasConflictAsync(
                    command.DoctorId,
                    command.ScheduledDate,
                    It.IsAny<TimeRange>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        _scheduleRepositoryMock
            .Setup(r =>
                r.GetActiveByDoctorAndDayAsync(
                    command.DoctorId,
                    command.ScheduledDate.DayOfWeek,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                Schedule.Create(
                    command.DoctorId,
                    command.ScheduledDate.DayOfWeek,
                    TimeRange.Create(command.StartTime, command.EndTime)
                )
            );

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<AppointmentConflictException>()
            .WithMessage(DomainErrors.Appointment.Conflict);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowUnauthorized_WhenNoSelfMembership()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1));
        var startTime = new TimeOnly(10);
        var endTime = new TimeOnly(11);
        var command = new ScheduleByPatientCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            scheduledDate,
            startTime,
            endTime
        );

        var targetPatient = CreateTargetPatient();
        var appointmentType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.Checkup,
            "Checkup",
            "Desc",
            EncounterDuration.FromMinutes(30),
            AgeEligibilityPolicy.Create(0, 100, false)
        );

        var schedule = Schedule.Create(
            command.DoctorId,
            scheduledDate.DayOfWeek,
            TimeRange.Create(startTime, endTime)
        );

        var doctor = Doctor.Create(
            Guid.CreateVersion7(),
            PersonName.Create("Test", null, "Doctor"),
            MedicalLicenseNumber.Create("LIC-167"),
            Guid.CreateVersion7(),
            "Bio",
            ConsultationRoom.Create(1, "Room", 1)
        );

        _patientRepositoryMock
            .Setup(r => r.GetByIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetPatient);
        doctor.SetId(command.DoctorId);
        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(command.DoctorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doctor);
        _appointmentTypeRepositoryMock
            .Setup(r => r.GetByIdAsync(command.AppointmentTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(appointmentType);
        _penaltyRepositoryMock
            .Setup(r =>
                r.GetHistoryByPatientIdAsync(command.TargetPatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([]);
        _scheduleRepositoryMock
            .Setup(r =>
                r.GetActiveByDoctorAndDayAsync(
                    command.DoctorId,
                    scheduledDate.DayOfWeek,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(schedule);
        _appointmentRepositoryMock
            .Setup(r =>
                r.HasActiveAppointmentForPatientAsync(
                    command.TargetPatientId,
                    appointmentType.Id,
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);
        _appointmentRepositoryMock
            .Setup(r =>
                r.HasConflictAsync(
                    command.DoctorId,
                    scheduledDate,
                    It.IsAny<TimeRange>(),
                    It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _familyMembershipRepositoryMock
            .Setup(r =>
                r.GetActiveMembershipAsync(
                    requesterUserId,
                    command.TargetPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = async () => await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<PatientAccessUnauthorizedException>()
            .WithMessage(DomainErrors.Patient.UnauthorizedAccess);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task<Guid>>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _appointmentRepositoryMock.Verify(
            r => r.CreateAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private Patient CreateTargetPatient()
    {
        var patient = Patient.CreateProfile(
            PersonName.Create("Test", null, "Patient"),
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

        patient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        patient.UpdateEmergencyContact(
            EmergencyContact.Create("Emergency", null, "Name", "555-1234567")
        );

        return patient;
    }
}
