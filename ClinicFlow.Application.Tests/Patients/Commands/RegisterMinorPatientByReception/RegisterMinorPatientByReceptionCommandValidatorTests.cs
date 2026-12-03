using ClinicFlow.Application.Patients.Commands.RegisterMinorPatientByReception;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Application.Tests.Patients.Commands.RegisterMinorPatientByReception;

public class RegisterMinorPatientByReceptionCommandValidatorTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly RegisterMinorPatientByReceptionCommandValidator _sut;

    public RegisterMinorPatientByReceptionCommandValidatorTests()
    {
        _sut = new RegisterMinorPatientByReceptionCommandValidator(_fakeTime);
    }

    [Fact]
    public void Validate_ShouldBeValid_WhenAllPropertiesAreProvidedAndValid()
    {
        // Arrange
        var command = CreateCommand();

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldBeValid_WhenOptionalPropertiesAreNull()
    {
        // Arrange
        var command = CreateCommand() with
        {
            MiddleName = null,
            SsnLast4 = null,
            DuplicateOverrideReason = null,
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenReceptionistUserIdIsEmpty()
    {
        // Arrange
        var command = CreateCommand() with { ReceptionistUserId = Guid.Empty };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.ReceptionistUserId)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenFirstNameIsEmpty(string? firstName)
    {
        // Arrange
        var command = CreateCommand() with { FirstName = firstName! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.FirstName)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenFirstNameIsTooShort()
    {
        // Arrange
        var command = CreateCommand() with
        {
            FirstName = new string('A', PersonName.MinimumLength - 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.FirstName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenFirstNameIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            FirstName = new string('A', PersonName.MaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.FirstName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenMiddleNameIsEmpty(string? middleName)
    {
        // Arrange
        var command = CreateCommand() with { MiddleName = middleName };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.MiddleName)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenMiddleNameIsTooShort()
    {
        // Arrange
        var command = CreateCommand() with
        {
            MiddleName = new string('A', PersonName.MinimumLength - 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.MiddleName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenMiddleNameIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            MiddleName = new string('A', PersonName.MaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.MiddleName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenLastNameIsEmpty(string? lastName)
    {
        // Arrange
        var command = CreateCommand() with { LastName = lastName! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LastName)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenLastNameIsTooShort()
    {
        // Arrange
        var command = CreateCommand() with
        {
            LastName = new string('A', PersonName.MinimumLength - 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LastName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenLastNameIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            LastName = new string('A', PersonName.MaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LastName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenDateOfBirthIsInTheFuture()
    {
        // Arrange
        var command = CreateCommand() with
        {
            DateOfBirth = DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddDays(1)),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.DateOfBirth)
            .WithErrorMessage(DomainErrors.Validation.ValueCannotBeInFuture);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenDateOfBirthIsDefault()
    {
        // Arrange
        var command = CreateCommand() with { DateOfBirth = default };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.DateOfBirth)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenSexAtBirthIsInvalid()
    {
        // Arrange
        var command = CreateCommand() with { SexAtBirth = (BiologicalSex)999 };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.SexAtBirth)
            .WithErrorMessage(DomainErrors.Validation.InvalidEnumValue);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenSexAtBirthIsUnspecified()
    {
        // Arrange
        var command = CreateCommand() with { SexAtBirth = BiologicalSex.Unspecified };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.SexAtBirth)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenAddressLineIsEmpty(string? addressLine)
    {
        // Arrange
        var command = CreateCommand() with { AddressLine = addressLine! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressLine)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressLineIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            AddressLine = new string('A', Address.LineMaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressLine)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressStateIsInvalid()
    {
        // Arrange
        var command = CreateCommand() with { AddressState = (AddressState)999 };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressState)
            .WithErrorMessage(DomainErrors.Validation.InvalidEnumValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenAddressPostalCodeIsEmpty(string? postalCode)
    {
        // Arrange
        var command = CreateCommand() with { AddressPostalCode = postalCode! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressPostalCode)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressPostalCodeIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            AddressPostalCode = new string('1', Address.PostalCodeMaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressPostalCode)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressCountryIsInvalid()
    {
        // Arrange
        var command = CreateCommand() with { AddressCountry = (Country)999 };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressCountry)
            .WithErrorMessage(DomainErrors.Validation.InvalidEnumValue);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    [InlineData("abcd")]
    [InlineData("1234\n")]
    [InlineData("1234\r\n")]
    public void Validate_ShouldHaveError_WhenSsnLast4HasInvalidFormat(string ssnLast4)
    {
        // Arrange
        var command = CreateCommand() with { SsnLast4 = ssnLast4 };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.SsnLast4)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenDuplicateOverrideReasonIsEmpty(string? reason)
    {
        // Arrange
        var command = CreateCommand() with { DuplicateOverrideReason = reason };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.DuplicateOverrideReason)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenDuplicateOverrideReasonIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            DuplicateOverrideReason = new string('A', Patient.MaxDuplicateOverrideReasonLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.DuplicateOverrideReason)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenGuardianUserIdIsEmpty()
    {
        // Arrange
        var command = CreateCommand() with { GuardianUserId = Guid.Empty };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.GuardianUserId)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenRelationshipIsInvalid()
    {
        // Arrange
        var command = CreateCommand() with { Relationship = (PatientRelationship)999 };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Relationship)
            .WithErrorMessage(DomainErrors.Validation.InvalidEnumValue);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenLegalAuthorityIsInvalid()
    {
        // Arrange
        var command = CreateCommand() with { LegalAuthority = (LegalAuthorityType)999 };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LegalAuthority)
            .WithErrorMessage(DomainErrors.Validation.InvalidEnumValue);
    }

    private RegisterMinorPatientByReceptionCommand CreateCommand() =>
        new(
            Guid.CreateVersion7(),
            "Princess Celestia",
            MiddleName: "Test",
            "Test",
            DateOnly.FromDateTime(_fakeTime.GetLocalNow().DateTime.AddYears(-10)),
            BiologicalSex.Female,
            "Canterlot",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            SsnLast4: "1234",
            DuplicateOverrideReason: "A crazy reason",
            Guid.CreateVersion7(),
            PatientRelationship.Parent,
            LegalAuthorityType.Parent
        );
}
