using ClinicFlow.Application.Appointments.Queries.DTOs;
using ClinicFlow.Application.Common.Models;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Interfaces.Repositories;
using MediatR;

namespace ClinicFlow.Application.Appointments.Queries.GetOwnAppointmentsByPatientId;

public sealed class GetOwnAppointmentsByPatientIdQueryHandler(
    IFamilyMembershipRepository familyMembershipRepository,
    IAppointmentRepository appointmentRepository,
    ICurrentUserService currentUser
) : IRequestHandler<GetOwnAppointmentsByPatientIdQuery, PaginatedList<PatientAppointmentDto>>
{
    /// <inheritdoc />
    public async Task<PaginatedList<PatientAppointmentDto>> Handle(
        GetOwnAppointmentsByPatientIdQuery request,
        CancellationToken cancellationToken
    )
    {
        if (
            !await familyMembershipRepository.HasActiveSelfMembershipAsync(
                currentUser.UserId,
                request.PatientId,
                cancellationToken
            )
        )
            throw new DomainValidationException(DomainErrors.Appointment.UnauthorizedAccess);

        var (items, totalCount) = await appointmentRepository.GetByPatientIdPaginatedAsync(
            request.PatientId,
            request.PageNumber,
            request.PageSize,
            cancellationToken
        );

        var dtos = items
            .Select(a => new PatientAppointmentDto(
                a.Id,
                a.PatientId,
                a.DoctorId,
                a.AppointmentTypeId,
                a.ScheduledDate,
                a.TimeSlot.Start,
                a.TimeSlot.End,
                a.Status,
                a.PatientNotes,
                a.ReceptionistNotes,
                a.GuardianNotes
            ))
            .ToList();

        return new PaginatedList<PatientAppointmentDto>(
            dtos,
            totalCount,
            request.PageNumber,
            request.PageSize
        );
    }
}
