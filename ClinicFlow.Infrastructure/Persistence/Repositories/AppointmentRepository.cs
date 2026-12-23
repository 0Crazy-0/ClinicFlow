using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace ClinicFlow.Infrastructure.Persistence.Repositories;

/// <summary>
/// Provides the repository implementation for <see cref="Appointment"/> persistence operations.
/// </summary>
public sealed class AppointmentRepository(ApplicationDbContext dbContext) : IAppointmentRepository
{
    public Task CreateAsync(Appointment appointment, CancellationToken cancellationToken = default)
    {
        if (dbContext.Entry(appointment).State is EntityState.Detached)
            dbContext.Appointments.Add(appointment);

        return Task.CompletedTask;
    }

    public async Task<Appointment?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default
    ) => await dbContext.Appointments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<Guid?> GetPatientIdByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .Appointments.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => (Guid?)a.PatientId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<(IReadOnlyList<Appointment> Items, int TotalCount)> GetByDoctorIdAndDateAsync(
        Guid doctorId,
        DateOnly date,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext
            .Appointments.AsNoTracking()
            .Where(a => a.DoctorId == doctorId && a.ScheduledDate == date);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(a => a.TimeSlot.Start)
            .ThenBy(a => a.SequenceNumber)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(
        IReadOnlyList<Appointment> Items,
        int TotalCount
    )> GetByDateRangePaginatedAsync(
        DateOnly startDate,
        DateOnly endDate,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext
            .Appointments.AsNoTracking()
            .Where(a => a.ScheduledDate >= startDate && a.ScheduledDate <= endDate);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(a => a.ScheduledDate)
            .ThenBy(a => a.TimeSlot.Start)
            .ThenBy(a => a.SequenceNumber)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(
        IReadOnlyList<Appointment> Items,
        int TotalCount
    )> GetByPatientIdPaginatedAsync(
        Guid patientId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext.Appointments.AsNoTracking().Where(a => a.PatientId == patientId);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(a => a.ScheduledDate)
            .ThenBy(a => a.TimeSlot.Start)
            .ThenBy(a => a.SequenceNumber)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <inheritdoc />
    public async Task<(
        IReadOnlyList<Appointment> Items,
        int TotalCount
    )> GetByPatientIdInCategoriesAsync(
        Guid patientId,
        IReadOnlyCollection<AppointmentCategory> allowedCategories,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext
            .Appointments.AsNoTracking()
            .Where(a => a.PatientId == patientId)
            .Where(a =>
                dbContext.AppointmentTypes.Any(t =>
                    t.Id == a.AppointmentTypeId && allowedCategories.Contains(t.Category)
                )
            );

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(a => a.ScheduledDate)
            .ThenBy(a => a.TimeSlot.Start)
            .ThenBy(a => a.SequenceNumber)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <inheritdoc />
    public async Task<(
        IReadOnlyList<Appointment> Items,
        int TotalCount
    )> GetMinorVisibleAppointmentsAsync(
        Guid patientId,
        IReadOnlyCollection<ProtectedCategory> excludedCategories,
        IReadOnlyCollection<ProtectedCategory> authorizedCategories,
        IReadOnlyCollection<Guid> authorizedAppointmentIds,
        Guid requesterUserId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default
    )
    {
        var query = dbContext
            .Appointments.AsNoTracking()
            .Where(a => a.PatientId == patientId)
            .Where(a =>
                authorizedAppointmentIds.Contains(a.Id)
                || a.ScheduledByUserId == requesterUserId
                || dbContext.AppointmentTypes.Any(t =>
                    t.Id == a.AppointmentTypeId
                    && (
                        t.ProtectedCareCategory == null
                        || !excludedCategories.Contains(t.ProtectedCareCategory.Value)
                        || authorizedCategories.Contains(t.ProtectedCareCategory.Value)
                    )
                )
            );

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(a => a.ScheduledDate)
            .ThenBy(a => a.TimeSlot.Start)
            .ThenBy(a => a.SequenceNumber)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<bool> HasUpcomingAppointmentRequiringGuardianForMinorAsync(
        Guid patientId,
        DateTime referenceTime,
        CancellationToken cancellationToken = default
    )
    {
        var today = DateOnly.FromDateTime(referenceTime);
        var nowTime = TimeOnly.FromDateTime(referenceTime);

        var candidates = await dbContext
            .Appointments.AsNoTracking()
            .Where(a =>
                a.PatientId == patientId
                && (
                    a.Status == AppointmentStatus.Scheduled
                    || a.Status == AppointmentStatus.CheckedIn
                    || a.Status == AppointmentStatus.RequiresReassignment
                )
                && (
                    a.ScheduledDate > today
                    || (a.ScheduledDate == today && a.TimeSlot.Start > nowTime)
                )
            )
            .Join(
                dbContext.AppointmentTypes.Where(t => t.AgePolicy.RequiresLegalGuardian),
                a => a.AppointmentTypeId,
                t => t.Id,
                (a, t) => new { a.ScheduledDate, t.AgePolicy }
            )
            .ToListAsync(cancellationToken);

        var patient = await dbContext
            .Patients.AsNoTracking()
            .SingleAsync(p => p.Id == patientId, cancellationToken);

        return candidates.Any(c =>
            c.AgePolicy.RequiresGuardianForAge(patient.GetAge(c.ScheduledDate))
        );
    }

    /// <inheritdoc />
    public async Task<bool> HasActiveAppointmentForPatientAsync(
        Guid patientId,
        Guid appointmentTypeId,
        Guid? excludeAppointmentId = null,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.Appointments.AnyAsync(
            a =>
                a.PatientId == patientId
                && a.AppointmentTypeId == appointmentTypeId
                && (
                    a.Status == AppointmentStatus.Scheduled
                    || a.Status == AppointmentStatus.RequiresReassignment
                )
                && (excludeAppointmentId == null || a.Id != excludeAppointmentId),
            cancellationToken
        );

    /// <inheritdoc/>
    public async Task<bool> HasConflictAsync(
        Guid doctorId,
        DateOnly scheduledDate,
        TimeRange timeRange,
        Guid? excludeAppointmentId = null,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext.Appointments.AnyAsync(
            a =>
                a.DoctorId == doctorId
                && a.ScheduledDate == scheduledDate
                && a.Status != AppointmentStatus.Cancelled
                && a.Status != AppointmentStatus.LateCancellation
                && a.Status != AppointmentStatus.RequiresReassignment
                && (excludeAppointmentId == null || a.Id != excludeAppointmentId)
                && a.TimeSlot.Start < timeRange.End
                && timeRange.Start < a.TimeSlot.End,
            cancellationToken
        );

    public async Task<IReadOnlyList<Appointment>> GetFutureScheduledByDoctorIdAsync(
        Guid doctorId,
        DateOnly referenceDate,
        CancellationToken cancellationToken = default
    ) =>
        await dbContext
            .Appointments.Where(a =>
                a.DoctorId == doctorId
                && a.ScheduledDate >= referenceDate
                && a.Status == AppointmentStatus.Scheduled
            )
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Appointment>> GetExpiredDisplacedAppointmentsAsync(
        DateTime referenceTime,
        CancellationToken cancellationToken = default
    )
    {
        var referenceDate = DateOnly.FromDateTime(referenceTime);
        var referenceTimeOnly = TimeOnly.FromDateTime(referenceTime);

        return await dbContext
            .Appointments.Where(a =>
                a.Status == AppointmentStatus.RequiresReassignment
                && (
                    a.ScheduledDate < referenceDate
                    || (a.ScheduledDate == referenceDate && a.TimeSlot.Start < referenceTimeOnly)
                )
            )
            .ToListAsync(cancellationToken);
    }
}
