using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;

namespace ClinicFlow.Domain.Services.Contexts.GuardianNotes;

public sealed record class UpdateGuardianNotesContext
{
    public required Patient TargetPatient { get; init; }
    public required AppointmentTypeDefinition AppointmentType { get; init; }
    public required FamilyMembership InitiatorMembership { get; init; }
    public DateTimeOffset ReferenceTime { get; init; }
    public required TimeZoneInfo ClinicTimeZone { get; init; }
    public IReadOnlyCollection<ProtectedCategory> AuthorizedCategories { get; init; } = [];
    public IReadOnlyCollection<Guid> AuthorizedAppointmentIds { get; init; } = [];
}
