using AwesomeAssertions;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Events.Users;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Args.Activation;
using ClinicFlow.Domain.Services.Contexts.Activation;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Domain.Tests.Services;

public class PatientAccountActivationServiceTests
{
    private readonly FakeTimeProvider _fakeTime = new();

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenUserIsNull()
    {
        // Arrange
        var patient = CreatePatient();
        var userId = Guid.CreateVersion7();
        var activationCode = CreateActivationCode(userId);
        var args = CreateValidArgs();
        var context = CreateValidContext(userId, patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(null!, activationCode, args, context);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenActivationCodeIsNull()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient);

        // Act
        var act = () => PatientAccountActivationService.TryActivate(user, null!, args, context);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenArgsIsNull()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var context = CreateValidContext(user.Id, patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, null!, context);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenNewPasswordHashIsNull()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs() with { NewPasswordHash = null! };
        var context = CreateValidContext(user.Id, patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenContextIsNull()
    {
        // Arrange
        var user = CreatePendingUser();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenSelfMembershipIsNull()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient) with { SelfMembership = null! };

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowArgumentNullException_WhenTargetPatientIsNull()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient) with { TargetPatient = null! };

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TryActivate_ShouldThrowDomainValidationException_WhenActivationCodeBelongsToDifferentUser()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(Guid.CreateVersion7());
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<DomainValidationException>()
            .WithMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void TryActivate_ShouldThrowDomainValidationException_WhenSelfMembershipBelongsToDifferentUser()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(Guid.CreateVersion7(), patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<DomainValidationException>()
            .WithMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void TryActivate_ShouldThrowDomainValidationException_WhenMembershipRoleIsNotSelf()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var nonSelfMembership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            30,
            _fakeTime.GetUtcNow()
        );

        var context = CreateValidContext(user.Id, patient) with
        {
            SelfMembership = nonSelfMembership,
        };

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<DomainValidationException>()
            .WithMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void TryActivate_ShouldThrowDomainValidationException_WhenSelfMembershipIsNotActive()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var closedMembership = FamilyMembership.CreateSelf(
            patient.Id,
            user.Id,
            _fakeTime.GetUtcNow()
        );

        closedMembership.CloseSelfMembership(_fakeTime.GetUtcNow().AddMinutes(1));

        var context = CreateValidContext(user.Id, patient) with
        {
            SelfMembership = closedMembership,
        };

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<DomainValidationException>()
            .WithMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void TryActivate_ShouldThrowDomainValidationException_WhenSelfMembershipPatientDoesNotMatchTargetPatient()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var membershipForOtherPatient = FamilyMembership.CreateSelf(
            Guid.CreateVersion7(),
            user.Id,
            _fakeTime.GetUtcNow()
        );

        var context = CreateValidContext(user.Id, patient) with
        {
            SelfMembership = membershipForOtherPatient,
        };

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<DomainValidationException>()
            .WithMessage(DomainErrors.Patient.DataMismatch);
    }

    [Fact]
    public void TryActivate_ShouldThrowBusinessRuleValidationException_WhenUserIsAlreadyActivated()
    {
        // Arrange
        var user = CreatePendingUser();
        user.Activate("existing-password-hash", _fakeTime.GetUtcNow());

        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.PatientActivationCode.Invalid);
    }

    [Fact]
    public void TryActivate_ShouldThrowBusinessRuleValidationException_WhenUserIsInactive()
    {
        // Arrange
        var user = CreatePendingUser();
        user.Deactivate();

        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient);

        // Act
        var act = () =>
            PatientAccountActivationService.TryActivate(user, activationCode, args, context);

        // Assert
        act.Should()
            .Throw<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.PatientActivationCode.Invalid);
    }

    [Fact]
    public void TryActivate_ShouldReturnFalseAndRecordFailedAttempt_WhenCodeDoesNotMatch()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs() with { IsCodeMatch = false };
        var context = CreateValidContext(user.Id, patient);

        // Act
        var result = PatientAccountActivationService.TryActivate(
            user,
            activationCode,
            args,
            context
        );

        // Assert
        result.Should().BeFalse();
        activationCode.FailedAttempts.Should().Be(1);
        activationCode.ConsumedAt.Should().BeNull();
        user.PasswordHash.Should().BeNull();
        user.ActivatedAt.Should().BeNull();
    }

    [Fact]
    public void TryActivate_ShouldReturnFalseAndRecordFailedAttempt_WhenActivationCodeIsInvalid()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient) with
        {
            ReferenceTime = _fakeTime.GetUtcNow().AddDays(PatientActivationCode.ValidityDays + 1),
        };

        // Act
        var result = PatientAccountActivationService.TryActivate(
            user,
            activationCode,
            args,
            context
        );

        // Assert
        result.Should().BeFalse();
        activationCode.FailedAttempts.Should().Be(1);
        activationCode.ConsumedAt.Should().BeNull();
        user.PasswordHash.Should().BeNull();
        user.ActivatedAt.Should().BeNull();
    }

    [Fact]
    public void TryActivate_ShouldReturnFalseAndRecordFailedAttempt_WhenDateOfBirthDoesNotMatch()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs() with { DateOfBirth = patient.DateOfBirth.AddDays(1) };
        var context = CreateValidContext(user.Id, patient);

        // Act
        var result = PatientAccountActivationService.TryActivate(
            user,
            activationCode,
            args,
            context
        );

        // Assert
        result.Should().BeFalse();
        activationCode.FailedAttempts.Should().Be(1);
        activationCode.ConsumedAt.Should().BeNull();
        user.PasswordHash.Should().BeNull();
        user.ActivatedAt.Should().BeNull();
    }

    [Fact]
    public void TryActivate_ShouldActivateUserAndConsumeCode_WhenAllConditionsAreMet()
    {
        // Arrange
        var user = CreatePendingUser();
        var patient = CreatePatient();
        var activationCode = CreateActivationCode(user.Id);
        var args = CreateValidArgs();
        var context = CreateValidContext(user.Id, patient);

        // Act
        var result = PatientAccountActivationService.TryActivate(
            user,
            activationCode,
            args,
            context
        );

        // Assert
        result.Should().BeTrue();
        user.PasswordHash.Should().Be(args.NewPasswordHash);
        user.ActivatedAt.Should().Be(context.ReferenceTime);
        activationCode.ConsumedAt.Should().Be(context.ReferenceTime);
        activationCode.FailedAttempts.Should().Be(0);
        user.DomainEvents.OfType<PatientAccountActivatedEvent>().Should().ContainSingle();
    }

    private static User CreatePendingUser() =>
        User.CreatePending(
            EmailAddress.Create("patient@clinicflow.test"),
            PhoneNumber.Create("+15551234567")
        );

    private Patient CreatePatient() =>
        Patient.CreateProfile(
            PersonName.Create("Sunset", null, "Shimmer"),
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime).AddYears(-30),
            BiologicalSex.Female,
            Address.Create(
                "Canterlot City",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            _fakeTime.GetUtcNow().UtcDateTime
        );

    private PatientActivationCode CreateActivationCode(Guid userId) =>
        PatientActivationCode.Issue(
            userId,
            "hashed-activation-code",
            Guid.CreateVersion7(),
            _fakeTime.GetUtcNow()
        );

    private PatientAccountActivationArgs CreateValidArgs() =>
        new()
        {
            IsCodeMatch = true,
            DateOfBirth = DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime).AddYears(-30),
            NewPasswordHash = "new-hashed-password",
        };

    private PatientAccountActivationContext CreateValidContext(Guid userId, Patient patient) =>
        new()
        {
            SelfMembership = FamilyMembership.CreateSelf(patient.Id, userId, _fakeTime.GetUtcNow()),
            TargetPatient = patient,
            ReferenceTime = _fakeTime.GetUtcNow(),
        };
}
