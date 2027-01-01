---
name: clinicflow-testing-domain
description: Use this skill alongside clinicflow-testing-base when writing tests for the ClinicFlow Domain layer. Covers reflection for BaseEntity.Id, Value Object test structure, Domain Event assertions, and exception classification for null guards.
---

# ClinicFlow Testing Domain

Specific rules and conventions for testing the Domain layer in ClinicFlow.

## Test Class Ordering

Every test class follows the production code order:

1. **Group by production member**: tests for the first service method (or entity member) come first, then the next, in the same order the members appear in production code.
2. **Success before failure**: inside each group, all success tests come first, followed by all failure tests.
3. **Production order inside each block**: order both the success tests and the failure tests by the order the production code reaches that path. Guard clauses and argument null checks come first, then business rules in the order they are evaluated.

Do not interleave success and failure tests and do not order tests alphabetically. Existing test classes already follow this order; keep it when adding or editing tests. This is the order applied in `AppointmentCancellationServiceTests`: the `CancelByPatient` tests come first, then `CancelByDoctor`, then `CancelByStaff` (production member order). Inside `CancelByPatient`, the success tests come before the failure tests, and the failure tests follow the guard order in production (`AppointmentIsNull`, `ContextIsNull`, `TargetPatientIsNull`, ..., `ArgsIsNull`, then the unauthorized and validation failures in the order they are thrown).

## Reflection for BaseEntity.Id

When a test needs to control an entity's `Id` (which has `private set`), use the shared extension:

```csharp
using ClinicFlow.Domain.Tests.Shared;

var doctor = Doctor.Create(...);
doctor.SetId(specificGuidNeededForTest);
```

This is in `EntityTestExtensions.cs` and uses reflection. Only use it when the test genuinely requires a specific Id.

## Value Object Tests

For value objects with computed/getter properties, the `// Act` section may be omitted; construction is the act:

```csharp
[Fact]
public void HasPriorWarnings_ShouldReturnTrue_WhenWarningsExist()
{
    // Arrange
    var history = new PenaltyHistory([...]);

    // Assert
    history.HasPriorWarnings.Should().BeTrue();
}
```

## Domain Event Assertions

When verifying that a specific domain event was emitted and is the only one of its type in the collection, standardize on the following pattern using `OfType<T>()` and `ContainSingle()`:

```csharp
entity.DomainEvents.OfType<XEvent>().Should().ContainSingle();
```

## Exception Classification in Null Guards

Domain services treat null contract arguments (plumbing parameters: entities, Args, Contexts, schedules, and their critical `required` object members such as `args.TargetPatient` or `context.Specialty`) as caller bugs, not business rule violations. The service uses `ArgumentNullException.ThrowIfNull(...)` and the test expects `ArgumentNullException`:

```csharp
[Fact]
public void CancelByStaff_ShouldThrowArgumentNullException_WhenReasonIsNull()
{
    // Arrange
    var appointment = CreateAppointment();
    var args = new StaffCancellationArgs { Reason = null! };

    // Act
    var act = () =>
        AppointmentCancellationService.CancelByStaff(
            appointment,
            args,
            new StaffCancellationContext
            {
                InitiatorUserId = Guid.CreateVersion7(),
                CancelledAt = _fakeTime.GetUtcNow(),
            }
        );

    // Assert
    act.Should().Throw<ArgumentNullException>();
}
```

Do not assert `WithParameterName(...)`; a plain exception-type assertion is the standard. Exception: when the guarded parameter is a collection consumed immediately by LINQ (`Any`, `Where`, `Select`, `FirstOrDefault`), assert `.WithParameterName("...")`. Without the guard, LINQ would still throw `ArgumentNullException` with param name `source`, so a plain type assertion cannot detect the missing guard.

### Scope of `ArgumentNullException.ThrowIfNull`

Only apply `ArgumentNullException.ThrowIfNull` to `required` object references (parameters and their `required` members), which are impossible to omit at compile time but could still be passed as `null` deliberately. Do **not** apply it to optional or non-`required` properties (primitives with default values, nullable strings, etc.); those states are validated by the domain's own business rules and must keep throwing the corresponding `DomainException` type.