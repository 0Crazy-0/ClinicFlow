using AwesomeAssertions;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.ValueObjects;
using ClinicFlow.Infrastructure.IntegrationTests.Shared;
using ClinicFlow.Infrastructure.Persistence;
using ClinicFlow.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Infrastructure.IntegrationTests.Persistence.Repositories;

public class AppointmentRepositoryTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly AppointmentRepository _sut = new(fixture.Context);
    private ApplicationDbContext Context => fixture.Context;

    public async ValueTask InitializeAsync()
    {
        await fixture.Respawner.ResetAsync(fixture.DbConnection);

        fixture.Context.ChangeTracker.Clear();
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task CreateAsync_ShouldAddAppointmentToDbContext()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));
        var timeRange = TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0));
        var (appointment, _, _) = await CreateAppointmentDraftAsync(scheduledDate, timeRange);

        // Act
        await _sut.CreateAsync(appointment, TestContext.Current.CancellationToken);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Assert
        var dbResult = await Context
            .Appointments.AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.Id == appointment.Id,
                TestContext.Current.CancellationToken
            );

        dbResult.Should().BeEquivalentTo(appointment);
    }

    [Fact]
    public async Task CreateAsync_ShouldNotReAdd_WhenEntityIsAlreadyTracked()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));
        var timeRange = TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0));
        var (appointment, _, _) = await CreateAppointmentDraftAsync(scheduledDate, timeRange);

        Context.Appointments.Add(appointment);
        Context.Entry(appointment).State = EntityState.Unchanged;

        // Act
        await _sut.CreateAsync(appointment, TestContext.Current.CancellationToken);

        // Assert
        Context.Entry(appointment).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnAppointment_WhenExists()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));
        var timeRange = TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0));
        var (appointment, _, _) = await CreateAppointmentDraftAsync(scheduledDate, timeRange);

        Context.Appointments.Add(appointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetByIdAsync(appointment.Id, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeEquivalentTo(appointment);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetByIdAsync(nonExistentId, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPatientIdByIdAsync_ShouldReturnPatientId_WhenExists()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));
        var timeRange = TimeRange.Create(new TimeOnly(9), new TimeOnly(10));
        var (appointment, _, _) = await CreateAppointmentDraftAsync(scheduledDate, timeRange);

        Context.Appointments.Add(appointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetPatientIdByIdAsync(
            appointment.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().Be(appointment.PatientId);
    }

    [Fact]
    public async Task GetPatientIdByIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetPatientIdByIdAsync(
            nonExistentId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetByDoctorIdAndDateAsync_ShouldReturnPaginatedAppointments_ForDoctorOnSpecificDate()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDoctorIdAndDateAsync(
            doctor.Id,
            scheduledDate,
            pageNumber: 1,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByDoctorIdAndDateAsync_ShouldReturnOnlyAppointmentsForRequestedDoctor()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (appointmentDoctor1, doctor1, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0))
        );

        Context.Appointments.Add(appointmentDoctor1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var (appointmentDoctor2, _, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0))
        );

        Context.Appointments.Add(appointmentDoctor2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDoctorIdAndDateAsync(
            doctor1.Id,
            scheduledDate,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);

        items.Should().ContainSingle().Which.Should().BeEquivalentTo(appointmentDoctor1);
    }

    [Fact]
    public async Task GetByDoctorIdAndDateAsync_ShouldReturnSecondPage_ForDoctorOnSpecificDate()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDoctorIdAndDateAsync(
            doctor.Id,
            scheduledDate,
            pageNumber: 2,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment2, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetByDoctorIdAndDateAsync_ShouldOrderBySequenceNumberAscending_WhenTimeRangeStartIsEqual()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDoctorIdAndDateAsync(
            doctor.Id,
            scheduledDate,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByDateRangePaginatedAsync_ShouldReturnAppointments_WithinRange()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var patient4 = await CreatePatientAsync();
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointmentOutOfRange = Appointment.Schedule(
            patient4.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(5),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointmentOutOfRange);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDateRangePaginatedAsync(
            baseDate.AddDays(1),
            baseDate.AddDays(2),
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByDateRangePaginatedAsync_ShouldReturnSecondPage()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDateRangePaginatedAsync(
            baseDate.AddDays(1),
            baseDate.AddDays(2),
            pageNumber: 2,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment3, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetByDateRangePaginatedAsync_ShouldOrderBySequenceNumberAscending_WhenScheduledDateAndTimeStartAreEqual()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByDateRangePaginatedAsync(
            scheduledDate,
            scheduledDate,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByPatientIdPaginatedAsync_ShouldReturnAppointments_ForPatient()
    {
        // Arrange
        var (doctor, patient1, apptType) = await SeedCommonEntitiesAsync();
        var apptType2 = await CreateAppointmentTypeAsync();
        var apptType3 = await CreateAppointmentTypeAsync();
        var patient2 = await CreatePatientAsync();
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            apptType2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            apptType3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointmentOtherPatient = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointmentOtherPatient);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdPaginatedAsync(
            patient1.Id,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByPatientIdPaginatedAsync_ShouldReturnSecondPage_ForPatient()
    {
        // Arrange
        var (doctor, patient1, apptType) = await SeedCommonEntitiesAsync();
        var apptType2 = await CreateAppointmentTypeAsync();
        var apptType3 = await CreateAppointmentTypeAsync();
        var patient2 = await CreatePatientAsync();
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            apptType2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            apptType3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointmentOtherPatient = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointmentOtherPatient);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdPaginatedAsync(
            patient1.Id,
            pageNumber: 2,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment3, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetByPatientIdPaginatedAsync_ShouldOrderBySequenceNumberAscending_WhenScheduledDateAndTimeStartAreEqual()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var apptType2 = await CreateAppointmentTypeAsync();
        var apptType3 = await CreateAppointmentTypeAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType2.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType3.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdPaginatedAsync(
            patient.Id,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByPatientIdInCategoriesAsync_ShouldReturnOnlyAllowedCategories()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var allowedType = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var otherType = await CreateAppointmentTypeAsync(AppointmentCategory.Cardiology);

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var allowedAppointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(allowedAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var otherAppointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            otherType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(otherAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdInCategoriesAsync(
            patient.Id,
            [AppointmentCategory.GeneralMedicine],
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);

        items
            .Should()
            .BeEquivalentTo([allowedAppointment], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByPatientIdInCategoriesAsync_ShouldReturnAppointmentsOrderedByScheduledDateThenTimeStart()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var allowedType1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var allowedType2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var allowedType3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdInCategoriesAsync(
            patient.Id,
            [AppointmentCategory.GeneralMedicine],
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByPatientIdInCategoriesAsync_ShouldOrderBySequenceNumberAscending_WhenScheduledDateAndTimeStartAreEqual()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var allowedType1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var allowedType2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var allowedType3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);

        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType1.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType2.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType3.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdInCategoriesAsync(
            patient.Id,
            [AppointmentCategory.GeneralMedicine],
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetByPatientIdInCategoriesAsync_ShouldReturnSecondPage()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var allowedType1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var allowedType2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var allowedType3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            allowedType3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdInCategoriesAsync(
            patient.Id,
            [AppointmentCategory.GeneralMedicine],
            pageNumber: 2,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);

        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment3, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetByPatientIdInCategoriesAsync_ShouldReturnEmpty_WhenAllowedListIsEmpty()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var apptType = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetByPatientIdInCategoriesAsync(
            patient.Id,
            [],
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(0);
        items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnOnlyAppointmentsForRequestedPatient()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);

        var patient1 = await CreatePatientAsync();
        var patient2 = await CreatePatientAsync();

        var type1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment1 = Appointment.Schedule(
            patient1.Id,
            doctor.Id,
            type1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            type2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient1.Id,
            [],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment1, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnAppointment_WhenIdIsExplicitlyAuthorized()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var hiddenType1 = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.MentalHealthCounseling
        );

        var hiddenType2 = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.MentalHealthCounseling
        );

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var grantedAppointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            hiddenType1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(grantedAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var hiddenAppointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            hiddenType2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(hiddenAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [],
            [grantedAppointment.Id],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(grantedAppointment, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnAppointment_WhenScheduledByRequester_EvenIfProtectedAndExcluded()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var hiddenType = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.MentalHealthCounseling
        );

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            hiddenType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            requesterId
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnAppointment_WhenTypeHasNoProtectedCategory()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var unprotectedType = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            unprotectedType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnAppointment_WhenProtectedCategoryIsNotExcluded()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync(); // patient has 30 years old

        // Isolates the not excluded branch: SubstanceAbuseTreatment is absent from
        // excludedCategories, so the row stays visible without any grant. In production
        // excludedCategories comes from ProtectedCategoryPolicy.GetProtectedCategoriesFor
        // and the handler rejects adults with MinorHistoryRequiresMinor, so an adult never
        // reaches this query and the policy returns empty at 18. From 12 to 17 both
        // MentalHealthCounseling and SubstanceAbuseTreatment require consent at 12, so both
        // would be excluded and this same row would stay hidden unless covered by an
        // authorized category, an authorized appointment id, or the scheduler exception.
        var protectedType = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.SubstanceAbuseTreatment
        );

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            protectedType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnAppointment_WhenExcludedButAuthorized()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var protectedType = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.MentalHealthCounseling
        );

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            protectedType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [ProtectedCategory.MentalHealthCounseling],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(1);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnEmpty_WhenExcludedAndNotAuthorized()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var protectedType = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.MentalHealthCounseling
        );

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            protectedType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(0);
        items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnEmpty_WhenTypeIsHidden_EvenIfAnotherVisibleTypeExists()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var hiddenType = await CreateAppointmentTypeAsync(
            AppointmentCategory.GeneralMedicine,
            ProtectedCategory.MentalHealthCounseling
        );

        await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var hiddenAppointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            hiddenType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(hiddenAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [ProtectedCategory.MentalHealthCounseling],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(0);
        items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnAppointmentsOrderedByScheduledDateThenTimeStart()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();

        var type1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);

        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);
        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldOrderBySequenceNumberAscending_WhenScheduledDateAndTimeStartAreEqual()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var type1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));
        var requesterId = Guid.CreateVersion7();

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type1.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type2.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type3.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 10,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);
        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2, appointment3], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnPaginatedAppointments()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var type1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [],
            [],
            [],
            requesterId,
            pageNumber: 1,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);
        items
            .Should()
            .BeEquivalentTo([appointment1, appointment2], options =>
                options.WithStrictOrdering().Excluding(a => a.DomainEvents)
            );
    }

    [Fact]
    public async Task GetMinorVisibleAppointmentsAsync_ShouldReturnSecondPage()
    {
        // Arrange
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var type1 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type2 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var type3 = await CreateAppointmentTypeAsync(AppointmentCategory.GeneralMedicine);
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var requesterId = Guid.CreateVersion7();

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type1.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type2.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            type3.Id,
            baseDate.AddDays(2),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var (items, totalCount) = await _sut.GetMinorVisibleAppointmentsAsync(
            patient.Id,
            [],
            [],
            [],
            requesterId,
            pageNumber: 2,
            pageSize: 2,
            TestContext.Current.CancellationToken
        );

        // Assert
        totalCount.Should().Be(3);
        items
            .Should()
            .ContainSingle()
            .Which.Should()
            .BeEquivalentTo(appointment3, options => options.Excluding(a => a.DomainEvents));
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnTrue_WhenMinorHasFutureAppointmentRequiringGuardian()
    {
        // Arrange
        var refTime = _fakeTime.GetLocalNow().DateTime;
        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "Pediatric Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(0, 17, true)
        );

        Context.AppointmentTypes.Add(guardianApptType);

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime.AddDays(1));
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnTrue_WhenMinorHasTodayFutureAppointmentRequiringGuardian()
    {
        // Arrange
        var noonToday = new DateTimeOffset(
            _fakeTime.GetLocalNow().DateTime.Date.AddHours(10),
            TimeSpan.Zero
        );
        _fakeTime.SetUtcNow(noonToday);
        var refTime = noonToday.DateTime;

        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "Pediatric Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(0, 17, true)
        );
        Context.AppointmentTypes.Add(guardianApptType);

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime);
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(14, 0), new TimeOnly(15, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenPatientIsAdultOnScheduledDate()
    {
        // Arrange
        var refTime = _fakeTime.GetLocalNow().DateTime;
        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "General Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(18, 65, true)
        );
        Context.AppointmentTypes.Add(guardianApptType);

        var adultPatient = Patient.CreateProfile(
            PersonName.Create("Adult", null, "Patient"),
            DateOnly.FromDateTime(refTime.AddYears(-25)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );

        adultPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        adultPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(adultPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime.AddDays(1));
        var appointment = Appointment.Schedule(
            adultPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            adultPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenAppointmentTypeDoesNotRequireGuardian()
    {
        // Arrange
        var refTime = _fakeTime.GetLocalNow().DateTime;
        var (doctor, _, standardApptType) = await SeedCommonEntitiesAsync();

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime.AddDays(1));
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            standardApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenAppointmentIsCancelled()
    {
        // Arrange
        var refTime = _fakeTime.GetLocalNow().DateTime;
        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "Pediatric Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(0, 17, true)
        );
        Context.AppointmentTypes.Add(guardianApptType);

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime.AddDays(1));
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        appointment.Cancel(Guid.CreateVersion7(), "Reason", _fakeTime.GetUtcNow());
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenAppointmentIsEarlierToday()
    {
        // Arrange
        var noonToday = new DateTimeOffset(
            _fakeTime.GetLocalNow().DateTime.Date.AddHours(14),
            TimeSpan.Zero
        );
        _fakeTime.SetUtcNow(noonToday);
        var refTime = noonToday.DateTime;

        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "Pediatric Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(0, 17, true)
        );
        Context.AppointmentTypes.Add(guardianApptType);

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime);
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenAppointmentWasInPastDayWithLaterStartTime()
    {
        // Arrange
        var noonToday = new DateTimeOffset(
            _fakeTime.GetLocalNow().DateTime.Date.AddHours(10),
            TimeSpan.Zero
        );
        _fakeTime.SetUtcNow(noonToday);
        var refTime = noonToday.DateTime;

        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "Pediatric Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(0, 17, true)
        );
        Context.AppointmentTypes.Add(guardianApptType);

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime.AddDays(-1));
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(14, 0), new TimeOnly(15, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenAppointmentStartsAtExactReferenceTimeToday()
    {
        // Arrange
        var noonToday = new DateTimeOffset(
            _fakeTime.GetLocalNow().DateTime.Date.AddHours(10),
            TimeSpan.Zero
        );
        _fakeTime.SetUtcNow(noonToday);
        var refTime = noonToday.DateTime;

        var (doctor, _, _) = await SeedCommonEntitiesAsync();

        var guardianApptType = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "Pediatric Consultation",
            "Desc",
            EncounterDuration.FromMinutes(20),
            AgeEligibilityPolicy.Create(0, 17, true)
        );
        Context.AppointmentTypes.Add(guardianApptType);

        var minorPatient = Patient.CreateProfile(
            PersonName.Create("Minor", null, "Child"),
            DateOnly.FromDateTime(refTime.AddYears(-5)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );
        minorPatient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        minorPatient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );
        Context.Patients.Add(minorPatient);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledDate = DateOnly.FromDateTime(refTime);
        var appointment = Appointment.Schedule(
            minorPatient.Id,
            doctor.Id,
            guardianApptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            Guid.CreateVersion7()
        );
        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            minorPatient.Id,
            refTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasUpcomingAppointmentRequiringGuardianForMinorAsync_ShouldReturnFalse_WhenNoAppointmentsExist()
    {
        // Arrange
        var patient = await CreatePatientAsync();

        // Act
        var result = await _sut.HasUpcomingAppointmentRequiringGuardianForMinorAsync(
            patient.Id,
            _fakeTime.GetLocalNow().DateTime,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnTrue_WhenScheduledExists()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            patient.Id,
            apptType.Id,
            null,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnTrue_WhenRequiresReassignmentExists()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );
        appointment.MarkAsRequiresReassignment();

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            patient.Id,
            apptType.Id,
            null,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnFalse_WhenOnlyCancelledExists()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );
        appointment.Cancel(Guid.CreateVersion7(), "Patient request", _fakeTime.GetUtcNow());

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            patient.Id,
            apptType.Id,
            null,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnFalse_WhenNoMatch()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            patient.Id,
            Guid.CreateVersion7(),
            null,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnFalse_WhenAppointmentBelongsToAnotherPatient()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var otherPatient = await CreatePatientAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            otherPatient.Id,
            apptType.Id,
            null,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnTrue_WhenExcludedIdDoesNotMatch()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            patient.Id,
            apptType.Id,
            Guid.CreateVersion7(),
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task SaveChangesAsync_ShouldThrowDbUpdateException_WhenDuplicateActiveAppointmentExists()
    {
        // Arrange
        // Active duplicates are prevented by the unique filtered index on (PatientId, AppointmentTypeId).
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(11), new TimeOnly(12)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);

        // Act
        var act = async () => await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task HasActiveAppointmentForPatientAsync_ShouldReturnFalse_WhenOnlySelfMatches()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(9), new TimeOnly(10)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveAppointmentForPatientAsync(
            patient.Id,
            apptType.Id,
            appointment.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnTrue_WhenOverlappingAppointmentExists()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeTrue();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenOverlappingAppointmentIsExcluded()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            existingAppointment.Id,
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnTrue_WhenOverlappingAppointmentExistsOtherThanExcluded()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var otherPatient = await CreatePatientAsync();
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var excludedAppointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            Guid.CreateVersion7()
        );
        excludedAppointment.ClearDomainEvents();

        var conflictingAppointment = Appointment.Schedule(
            otherPatient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            Guid.CreateVersion7()
        );

        conflictingAppointment.ClearDomainEvents();

        Context.Appointments.Add(excludedAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Context.Appointments.Add(conflictingAppointment);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            excludedAppointment.Id,
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeTrue();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenNoOverlappingAppointment()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenNewAppointmentEndsExactlyWhenExistingBegins()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0))
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenOverlappingAppointmentIsOnDifferentDate()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var differentDate = scheduledDate.AddDays(1);

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            differentDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenOverlappingAppointmentIsForDifferentDoctor()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, _, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var doctorUserA = await CreateUserAsync(UserRole.Doctor);
        var doctorA = await CreateDoctorAsync(doctorUserA.Id);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctorA.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenOverlappingAppointmentIsCancelled()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );
        existingAppointment.Cancel(Guid.CreateVersion7(), "Reason", _fakeTime.GetUtcNow());

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenOverlappingAppointmentIsLateCancelled()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );

        existingAppointment.CancelLate(
            Guid.CreateVersion7(),
            "Late Cancelled",
            _fakeTime.GetUtcNow()
        );

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task HasConflictAsync_ShouldReturnFalse_WhenOverlappingAppointmentRequiresReassignment()
    {
        // Arrange
        var scheduledDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1));

        var (existingAppointment, doctor, _) = await CreateAppointmentDraftAsync(
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 0), new TimeOnly(11, 0))
        );
        existingAppointment.MarkAsRequiresReassignment();

        Context.Appointments.Add(existingAppointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var hasConflict = await _sut.HasConflictAsync(
            doctor.Id,
            scheduledDate,
            TimeRange.Create(new TimeOnly(10, 30), new TimeOnly(11, 30)),
            cancellationToken: TestContext.Current.CancellationToken
        );

        // Assert
        hasConflict.Should().BeFalse();
    }

    [Fact]
    public async Task GetFutureScheduledByDoctorIdAsync_ShouldReturnOnlyFutureScheduledAppointments()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(-1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(11, 0), new TimeOnly(12, 0)),
            Guid.CreateVersion7()
        );

        appointment3.Cancel(Guid.CreateVersion7(), "cancelled", _fakeTime.GetUtcNow());

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var results = await _sut.GetFutureScheduledByDoctorIdAsync(
            doctor.Id,
            baseDate,
            TestContext.Current.CancellationToken
        );

        // Assert
        results.Should().ContainSingle().Which.Should().BeEquivalentTo(appointment1);
    }

    [Fact]
    public async Task GetFutureScheduledByDoctorIdAsync_ShouldReturnAppointment_WhenScheduledDateEqualsReferenceDate()
    {
        // Arrange
        var baseDate = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime);
        var (appointment, doctor, _) = await CreateAppointmentDraftAsync(
            baseDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0))
        );

        Context.Appointments.Add(appointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var results = await _sut.GetFutureScheduledByDoctorIdAsync(
            doctor.Id,
            baseDate,
            TestContext.Current.CancellationToken
        );

        // Assert
        results.Should().ContainSingle().Which.Should().BeEquivalentTo(appointment);
    }

    [Fact]
    public async Task GetExpiredDisplacedAppointmentsAsync_ShouldReturnRequiresReassignmentAppointmentsInPast()
    {
        // Arrange
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();
        var patient2 = await CreatePatientAsync();
        var patient3 = await CreatePatientAsync();
        var baseTime = _fakeTime.GetLocalNow().DateTime;
        var baseDate = DateOnly.FromDateTime(baseTime);

        var appointment1 = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            baseDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        appointment1.MarkAsRequiresReassignment();

        Context.Appointments.Add(appointment1);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment2 = Appointment.Schedule(
            patient2.Id,
            doctor.Id,
            apptType.Id,
            baseDate.AddDays(1),
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        appointment2.MarkAsRequiresReassignment();

        Context.Appointments.Add(appointment2);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var appointment3 = Appointment.Schedule(
            patient3.Id,
            doctor.Id,
            apptType.Id,
            baseDate,
            TimeRange.Create(new TimeOnly(9, 0), new TimeOnly(10, 0)),
            Guid.CreateVersion7()
        );

        Context.Appointments.Add(appointment3);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var results = await _sut.GetExpiredDisplacedAppointmentsAsync(
            baseTime.Date.AddHours(12),
            TestContext.Current.CancellationToken
        );

        // Assert
        results.Should().ContainSingle().Which.Should().BeEquivalentTo(appointment1);
    }

    [Fact]
    public async Task GetExpiredDisplacedAppointmentsAsync_ShouldNotReturnAppointment_WhenScheduledForTodayInFuture()
    {
        // Arrange
        var baseTime = _fakeTime.GetLocalNow().DateTime;
        var baseDate = DateOnly.FromDateTime(baseTime);
        var (appointment, _, _) = await CreateAppointmentDraftAsync(
            baseDate,
            TimeRange.Create(new TimeOnly(13, 0), new TimeOnly(14, 0))
        );

        appointment.MarkAsRequiresReassignment();

        Context.Appointments.Add(appointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var results = await _sut.GetExpiredDisplacedAppointmentsAsync(
            baseTime.Date.AddHours(12),
            TestContext.Current.CancellationToken
        );

        // Assert
        results.Should().BeEmpty();
    }

    [Fact]
    public async Task GetExpiredDisplacedAppointmentsAsync_ShouldNotReturnAppointment_WhenStartTimeEqualsReferenceTime()
    {
        // Arrange
        var baseTime = _fakeTime.GetLocalNow().DateTime;
        var baseDate = DateOnly.FromDateTime(baseTime);
        var (appointment, _, _) = await CreateAppointmentDraftAsync(
            baseDate,
            TimeRange.Create(new TimeOnly(13, 0), new TimeOnly(14, 0))
        );

        appointment.MarkAsRequiresReassignment();

        Context.Appointments.Add(appointment);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var results = await _sut.GetExpiredDisplacedAppointmentsAsync(
            baseTime.Date.AddHours(13),
            TestContext.Current.CancellationToken
        );

        // Assert
        results.Should().BeEmpty();
    }

    private async Task<(
        Appointment Appointment,
        Doctor Doctor,
        Patient Patient
    )> CreateAppointmentDraftAsync(DateOnly scheduledDate, TimeRange timeRange)
    {
        var (doctor, patient, apptType) = await SeedCommonEntitiesAsync();

        var appointment = Appointment.Schedule(
            patient.Id,
            doctor.Id,
            apptType.Id,
            scheduledDate,
            timeRange,
            Guid.CreateVersion7()
        );
        appointment.ClearDomainEvents();

        return (appointment, doctor, patient);
    }

    private async Task<AppointmentTypeDefinition> CreateAppointmentTypeAsync()
    {
        var entity = AppointmentTypeDefinition.Create(
            AppointmentCategory.Other,
            AppointmentPurpose.FirstConsultation,
            "name",
            "Desc",
            EncounterDuration.FromMinutes(20)
        );

        Context.AppointmentTypes.Add(entity);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return entity;
    }

    private async Task<AppointmentTypeDefinition> CreateAppointmentTypeAsync(
        AppointmentCategory category,
        ProtectedCategory? protectedCareCategory = null
    )
    {
        var entity = AppointmentTypeDefinition.Create(
            category,
            AppointmentPurpose.FirstConsultation,
            "name",
            "Desc",
            EncounterDuration.FromMinutes(20),
            protectedCareCategory: protectedCareCategory
        );

        Context.AppointmentTypes.Add(entity);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return entity;
    }

    private async Task<(
        Doctor Doctor,
        Patient Patient,
        AppointmentTypeDefinition AppointmentType
    )> SeedCommonEntitiesAsync()
    {
        var doctorUser = await CreateUserAsync(UserRole.Doctor);
        var doctor = await CreateDoctorAsync(doctorUser.Id);
        var patient = await CreatePatientAsync();
        var apptType = await CreateAppointmentTypeAsync();

        return (doctor, patient, apptType);
    }

    private async Task<User> CreateUserAsync(UserRole role)
    {
        var email = EmailAddress.Create($"{Guid.CreateVersion7()}@clinic.com");
        var phone = PhoneNumber.Create($"+1555{Random.Shared.Next(1000000, 9999999)}");
        var user = User.Create(email, "password", phone, role, _fakeTime.GetUtcNow());

        Context.Users.Add(user);

        await Context.SaveChangesAsync();

        return user;
    }

    private async Task<Doctor> CreateDoctorAsync(Guid userId)
    {
        var specialty = MedicalSpecialty.Create("Cardiology", "Desc", 30, 24);
        var roomNumber = Random.Shared.Next(
            ConsultationRoom.MinimumNumber,
            ConsultationRoom.MaximumNumber + 1
        );

        var floor = Random.Shared.Next(
            ConsultationRoom.MinimumFloor,
            ConsultationRoom.MaximumFloor + 1
        );

        Context.MedicalSpecialties.Add(specialty);

        await Context.SaveChangesAsync();

        var doctor = Doctor.Create(
            userId,
            PersonName.Create("Dr.", null, "Watson"),
            MedicalLicenseNumber.Create("licenseNumber"),
            specialty.Id,
            "Desc",
            ConsultationRoom.Create(roomNumber, $"Room {roomNumber}", floor)
        );

        Context.Doctors.Add(doctor);

        await Context.SaveChangesAsync();

        return doctor;
    }

    private async Task<Patient> CreatePatientAsync()
    {
        var refTime = _fakeTime.GetLocalNow().DateTime;
        var patient = Patient.CreateProfile(
            PersonName.Create("John", null, "Doe"),
            DateOnly.FromDateTime(refTime.AddYears(-30)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            refTime
        );

        patient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        patient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );

        Context.Patients.Add(patient);

        await Context.SaveChangesAsync();

        return patient;
    }
}
