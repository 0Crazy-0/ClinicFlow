# ClinicFlow AI Agent Context

> This document is the single source of truth for any AI assistant working on this codebase.
> Read it completely before writing any code. Violating these rules is unacceptable.

## Project Overview

**ClinicFlow** is a clinical management and appointment scheduling system built with **.NET / C#** following strict **Domain-Driven Design (DDD)** and **CQRS** (Command Query Responsibility Segregation) principles.

The system handles:

- Management of doctors, medical specialties, and schedules.
- Appointment scheduling, rescheduling, cancellation, check-in, start, completion, and no-show marking, all with strict business rules per actor role (Doctor, Patient, Staff).
- Patient management, family members, medical profiles, and penalty/blocking systems for non-compliance.
- Medical records with clinical forms, templates, and JSON schema validation.

**Status:** Under active development. Domain, Application, and Infrastructure layers are established. The Presentation (API) layer is not yet implemented.

---

## Architecture

### Layer Structure

```
ClinicFlow.Domain              → Pure domain: entities, value objects, enums, events, exceptions, services, policies
ClinicFlow.Domain.Tests        → Unit tests for the domain layer
ClinicFlow.Application         → CQRS orchestration: commands, queries, handlers, validators, behaviors
ClinicFlow.Application.Tests   → Unit tests for the application layer
ClinicFlow.Infrastructure      → Persistence (EF Core, configurations, migrations, seeding, repository implementations), Unit of Work
ClinicFlow.Infrastructure.Tests → Unit tests for the infrastructure layer (services, time, EF Core model, UnitOfWork)
ClinicFlow.Infrastructure.IntegrationTests → Integration tests against real PostgreSQL via Testcontainers (repository implementations, seeding, DbContext integration, UnitOfWork locking)
ClinicFlow.Architecture.Tests  → Architecture tests enforcing layer dependency rules (ArchUnitNET)
```

**Future layers** (not yet created):

- `ClinicFlow.API` ASP.NET Core Web API / Minimal APIs

### Technology Stack

| Layer | Libraries |
|---|---|
| **Domain** | Zero external packages. No NuGet dependencies allowed. |
| **Application** | MediatR, FluentValidation.DependencyInjectionExtensions, Microsoft.Extensions.DependencyInjection.Abstractions |
| **Infrastructure** | EF Core (Relational, Design), Npgsql.EntityFrameworkCore.PostgreSQL, Microsoft.Extensions.Configuration.Binder, Bogus |
| **Tests (Domain)** | xunit.v3, AwesomeAssertions, Moq, Microsoft.Extensions.TimeProvider.Testing |
| **Tests (Application)** | xunit.v3, AwesomeAssertions, Moq, Microsoft.Extensions.TimeProvider.Testing |
| **Tests (Infrastructure)** | xunit.v3, AwesomeAssertions, Moq, Microsoft.Extensions.TimeProvider.Testing, EF Core (InMemory) |
| **Tests (Infrastructure Integration)** | xunit.v3, AwesomeAssertions, Moq, Microsoft.Extensions.TimeProvider.Testing, EF Core (Relational), Respawn, Testcontainers.PostgreSql |
| **Tests (Architecture)** | xunit.v3, AwesomeAssertions, TngTech.ArchUnitNET.xUnitV3 |

Package versions are centrally managed in `Directory.Packages.props` (single source of truth). Do not hardcode versions here or in `.csproj` files.

### Key Dependency Flow

```
Domain ← Application ← Infrastructure ← API
   ↑          ↑              ↑
   └─ Zero    └─ MediatR     └─ EF Core
     packages   FluentVal
```

---

## Domain Layer Rules

### Absolute Prohibitions

1. **No external NuGet packages**. The domain layer must have zero `PackageReference` entries.
2. **No external namespaces**. Only `using` statements referencing `ClinicFlow.Domain` namespaces or the **Base Class Library (BCL)**, e.g. `System.*` namespaces that ship with the .NET SDK itself, are allowed. No `using` referencing any external NuGet package namespace.
3. **No infrastructure queries**. Domain services never inject repositories or make database calls. They receive pre-fetched data from the Application layer.
4. **No interfaces injected**. Domain services must not depend on injected interfaces. The single exception is infrastructure validation policies (see [Policy Pattern](#policy-pattern)).

### Entity Design

- All entities inherit from `BaseEntity` which provides `Id` (Guid, private set), `IsDeleted` (soft-delete), and `DomainEvents`.
- Entities use the **Factory Method** pattern. Construction is done through static `Create(...)` or `Schedule(...)` methods, never through direct `new` (constructors are parameterless and protected/private for ORM compatibility).
- Entity methods that **require a Domain Service** to function must be `internal`. Methods that work independently are `public`. This visibility convention communicates architectural intent.

### Property Naming. Role over Type

- Never name a property exactly the same as its type. The property name must describe the role the value plays inside the owning entity, not repeat the type name. Matching names create ambiguity between the member and the type in readings, reviews, and EF Core mappings.
- Apply this to entities, value objects, Args, and Contexts.

```csharp
// ❌ Forbidden: property name repeats the type name
public TimeRange TimeRange { get; private set; }
public ConsultationRoom ConsultationRoom { get; private set; }
public EmergencyContact EmergencyContact { get; private set; }

// ✅ Allowed: name describes the role inside the owner
public TimeRange TimeSlot { get; private set; }             // Appointment, Schedule
public ConsultationRoom Room { get; private set; }          // Doctor
public EmergencyContact Contact { get; private set; }      // Patient
public BloodType BloodGroup { get; private set; }          // Patient
public PhoneNumber Phone { get; private set; }              // User, EmergencyContact
public DayOfWeek Weekday { get; private set; }              // Schedule
```

### Domain Errors

All error messages are standardized constants in `DomainErrors` (`ClinicFlow.Domain/Common/DomainErrors.cs`), organized by subdomain:

```csharp
DomainErrors.General.NotFound          // "ENTITY_NOT_FOUND"
DomainErrors.Appointment.CannotCancel  // "CANCELLATION_NOT_ALLOWED"
DomainErrors.Validation.ValueRequired  // "VALUE_REQUIRED"
```

New exceptions must reference existing constants or add new ones to `DomainErrors`. Never use hardcoded error strings.

### Guard Clauses

Identical input validations in entities and value objects must use `Guard` (`ClinicFlow.Domain/Common/Guard.cs`), never inline `if`/`throw` blocks. `Guard` throws `DomainValidationException` with the standardized code: `NotNull` reports `RequiredFieldNull`, `NotEmpty`/`NotDefault`/`NotNullOrWhiteSpace` report `ValueRequired`, `IsDefined` reports `InvalidEnumValue`.

Domain services keep `ArgumentNullException.ThrowIfNull` for contract nulls (entities, Args, Contexts). It must never be replaced by `Guard`.

### Exception Hierarchy

```
DomainException (abstract base)
├── BusinessRuleValidationException  → business rule violations
├── DomainValidationException        → input/state validation failures
├── EntityNotFoundException          → entity not found (includes EntityName + Id)
└── Specific exceptions (in Exceptions/<Subdomain>/)
    ├── AppointmentCancellationNotAllowedException
    ├── AppointmentCancellationUnauthorizedException
    ├── AppointmentConflictException
    ├── PatientBlockedException
    ├── DoctorNotAvailableException
    └── ... (each under its subdomain folder)
```

### Context and Args Pattern

Domain services use a **Context + Args** pattern to separate state from intent:

**Context** = what exists in the world for validation (entities recovered by Application, derived flags/counts, identity, clock/timezone). One per operation, often per role to mirror Args:

```csharp
// Services/Contexts/Rescheduling/PatientReschedulingContext.cs
public sealed record class PatientReschedulingContext
{
    public required Patient TargetPatient { get; init; }
    public required AppointmentTypeDefinition AppointmentType { get; init; }
    public IReadOnlyList<PatientPenalty> Penalties { get; init; } = [];
    public required Schedule DoctorSchedule { get; init; }
    public required FamilyMembership InitiatorMembership { get; init; }
    public required TimeZoneInfo ClinicTimeZone { get; init; }
}
```

**Args** = what the actor wants to do (new data only: dates, slots, notes, Reason, form data, clinical judgments, destination selection). Never entities, identity, or clock values:

```csharp
// Services/Args/Scheduling/DoctorSchedulingArgs.cs
public sealed record DoctorSchedulingArgs
{
    public DateOnly ScheduledDate { get; init; }
    public required TimeRange RequestedTimeSlot { get; init; }
    public bool HasGuardianConsentVerified { get; init; }
}
```

**When to use Args:** If a method needs both world state and actor intent, split them: Context carries the world, Args carries the intent, even when one side is small (e.g., `PatientCancellationArgs` holds only `Reason`). Each role (Doctor, Patient, Staff, Guardian) gets its own Args reflecting that role's business rules. When there is no actor intent beyond the world itself (e.g., consent grants), the service takes only the Context and no Args record exists.

Mutating services keep the subject entity as an explicit first parameter (`appointment`, `record`); it is not part of the Context.

### Domain Events

- Events use past-tense naming: `AppointmentCancelledEvent`, `AppointmentScheduledEvent`, `AppointmentMarkedAsNoShowEvent`.
- Events are raised via `entity.AddDomainEvent(new XxxEvent(...))` inside domain logic.

### Policy Pattern

The only exception to the "no interfaces in domain" rule is when validation requires infrastructure (e.g., JSON schema validation). This is done through policies:

```csharp
// IJsonSchemaValidator is an interface defined in the Domain layer,
// implemented in Infrastructure, injected via DI into the Policy class.
public class MetadataFormValidationPolicy(IJsonSchemaValidator jsonSchemaValidator) { ... }
```

---

## Application Layer Rules

### Commands and Queries

- Every Command/Query must be `sealed record` with a primary constructor:

```csharp
public sealed record CancelAppointmentByDoctorCommand(
    Guid AppointmentId,
    Guid InitiatorUserId,
    string? Reason
) : IRequest;
```

- Queries that return data use `IRequest<TResult>`.

### Validators

- Every Command/Query with **at least 1 parameter** must have a corresponding `Validator` class using FluentValidation.
- Commands/Queries with **no parameters** do not need a validator.

```
// Has parameters → needs validator
GetPenaltiesByPatientIdQuery(Guid PatientId) → GetPenaltiesByPatientIdQueryValidator ✓

// No parameters → no validator
GetActiveBlockedPatientsQuery() → No validator needed ✓
```


### Handlers

- Every Handler must be `sealed class` with a primary constructor:

```csharp
public sealed class CancelAppointmentByDoctorCommandHandler(
    TimeProvider timeProvider,
    IAppointmentRepository appointmentRepository,
    IDoctorRepository doctorRepository,
    IMedicalSpecialtyRepository specialtyRepository,
    IUnitOfWork unitOfWork
) : IRequestHandler<CancelAppointmentByDoctorCommand> { ... }
```

### Null-Check Pattern for Entity Fetching

When fetching an entity that business logic requires, always use this pattern:

```csharp
var appointment =
    await appointmentRepository.GetByIdAsync(request.AppointmentId, cancellationToken)
    ?? throw new EntityNotFoundException(
        DomainErrors.General.NotFound,
        nameof(Appointment),
        request.AppointmentId
    );
```
### Conditional Logic Prohibition
**Branching logic that decides between multiple business outcomes must live in the Domain layer.** The Application layer only orchestrates: fetch → delegate to domain → persist.

Guard clauses are the accepted exception to this rule. A guard clause evaluates a single condition, once, (a `null` check on an entity, or a `bool` returned by a repository, evaluated directly) and either throws a domain exception or lets execution continue. It does not branch into multiple business outcomes, it only decides whether to proceed or fail fast.

```csharp
// ✅ Allowed: single condition, evaluated once, throws or continues
if (await appointmentRepository.HasConflictAsync(doctorId, scheduledDate, timeRange, cancellationToken))
    throw new AppointmentConflictException(
        DomainErrors.Appointment.Conflict,
        doctorId,
        scheduledDate.ToDateTime(timeRange.Start)
    );
```

```csharp
// ❌ Forbidden: branching that decides between multiple business outcomes
if (specialty.IsCancellationAllowed(appointmentDateTime, referenceTime))
{
    appointment.Cancel(userId, reason, cancelledDate);
}
else
{
    appointment.CancelLate(userId, reason, cancelledDate);
}
```

The second example is decision logic (it picks *what to do*) and belongs in the Domain layer, as already implemented in `AppointmentCancellationService.CancelByPatient`.
### Time Abstraction

Always use `TimeProvider` (abstract class) instead of `DateTime.UtcNow` or `DateTimeOffset.UtcNow`. Inject `TimeProvider` via the primary constructor. Call `timeProvider.GetUtcNow()` for point-in-time, audit, and security timestamps (`DateTimeOffset` in UTC). Call `timeProvider.GetLocalNow().DateTime` and `timeProvider.LocalTimeZone` for clinic wall clock business rules (calendar dates, operating hours, DST checks) in the configured clinic timezone (`ClinicOptions`, default `America/Los_Angeles`).

---

## Testing Rules

### General Rules
See the [clinicflow-testing-base](.agents/skills/clinicflow-testing-base/SKILL.md) skill for general principles, naming conventions, and basic testing configurations.

### Domain Rules
See the [clinicflow-testing-domain](.agents/skills/clinicflow-testing-domain/SKILL.md) skill for rules regarding reflection for BaseEntity.Id, Value Object tests, and Domain Event assertions.

### Application Rules
See the [clinicflow-testing-application](.agents/skills/clinicflow-testing-application/SKILL.md) skill for rules regarding Callback Pattern, EntityNotFoundException, UnitOfWork verification, Create Handler Split, and Repository Write verification.

### Infrastructure Rules
See the [clinicflow-testing-repositories](.agents/skills/clinicflow-testing-repositories/SKILL.md) skill for rules regarding PostgresFixture lifecycle, Respawner reset, test data seeding helpers, and the soft-delete testing triad. Those database-backed tests live in `ClinicFlow.Infrastructure.IntegrationTests`; `ClinicFlow.Infrastructure.Tests` holds the unit tests and requires no database.

---

## Code Style

### Language

- All code (classes, methods, variables, namespaces, comments, XML docs) must be in **English**.
- Chat/discussions with the developer can be in **Spanish**.
- The developer handles commits manually, never auto-commit.

### C# Preferences

- Do not abuse `sealed`. Test classes must never be sealed. Limit its usage to specific, well-justified cases in production code (e.g., handlers, commands, validators, args, contexts).
- Use `record` for immutable data structures (commands, queries, args, contexts).
- Use primary constructors for dependency injection in handlers and for data in commands.
- Nullable reference types are active. Respect nullability annotations.

### XML Documentation Rules

1. **Only document when it adds value**. Do not document self-explanatory members.
2. **Never document test classes**. No XML docs in `*Tests.cs`, `*Fixture.cs`, or any test project file.
3. **Start `<summary>` with a third-person verb**: "Marks the appointment as...", "Validates the patient's..."
4. **Do not repeat the member name** in the documentation.
5. **Use `<inheritdoc/>`** on interface implementations instead of repeating docs.
6. **Use `<remarks>`** only for non-obvious business constraints or design decisions.
7. **Always write documentation in English**.
8. **Never use the em-dash (`—`) or standard hyphen (`-`) as a separator** in documentation or comments. Use a period, comma, or colon instead.

```csharp
// ❌ No value added. Name says it all
/// <summary>
/// Gets the patient name.
/// </summary>
public string Name { get; set; }

// ✅ Adds value. Explains non-obvious constraint
/// <summary>
/// Marks the appointment as a no-show. Can only be executed if the appointment is in a confirmed state.
/// </summary>
internal void MarkAsNoShow() { }
```

---

## Interaction Rules with Developer

### Mandatory. Ask Before Acting

1. **Before installing any NuGet package** in any layer (including test projects), propose it, explain why, and wait for approval.
2. **Before modifying significant domain business logic**, explain the proposed change, the reasoning, and wait for discussion.

### Prohibited Actions

- Never install packages in `ClinicFlow.Domain`.
- Never name a property exactly like its type (see [Property Naming. Role over Type](#property-naming-role-over-type)).
- Never write inline identical input validations in entities or value objects. Use `Guard`.
- Never add branching logic (multiple business outcomes) in the Application layer handlers. Single-condition guard clauses are allowed: they either throw a domain exception or let execution continue (see [Conditional Logic Prohibition](#conditional-logic-prohibition)).
- Never create test helpers with conditional logic.
- Never use `DateTime.UtcNow` / `DateTimeOffset.UtcNow` directly. Always use `TimeProvider`.
- Never skip writing tests for new features.
- Never auto-commit or auto-push.
