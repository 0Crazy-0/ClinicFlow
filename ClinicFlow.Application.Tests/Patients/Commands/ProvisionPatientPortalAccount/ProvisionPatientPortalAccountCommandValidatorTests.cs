using ClinicFlow.Application.Patients.Commands.ProvisionPatientPortalAccount;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace ClinicFlow.Application.Tests.Patients.Commands.ProvisionPatientPortalAccount;

public class ProvisionPatientPortalAccountCommandValidatorTests
{
    private readonly ProvisionPatientPortalAccountCommandValidator _sut;

    public ProvisionPatientPortalAccountCommandValidatorTests()
    {
        _sut = new ProvisionPatientPortalAccountCommandValidator();
    }

    [Fact]
    public void Validate_ShouldBeValid_WhenAllPropertiesAreValid()
    {
        // Arrange
        var command = CreateCommand();

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenPatientIdIsEmpty()
    {
        // Arrange
        var command = CreateCommand() with { PatientId = Guid.Empty };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.PatientId)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenEmailIsEmpty(string? email)
    {
        // Arrange
        var command = CreateCommand() with { Email = email! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("user @mail.com")]
    [InlineData("user@ mail.com")]
    [InlineData("user@mail .com")]
    [InlineData("derpy@clinic.com\n")]
    [InlineData("derpy@clinic.com\r\n")]
    public void Validate_ShouldHaveError_WhenEmailHasInvalidFormat(string email)
    {
        // Arrange
        var command = CreateCommand() with { Email = email };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenEmailIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            Email = new string('a', EmailAddress.MaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenPhoneIsEmpty(string? phone)
    {
        // Arrange
        var command = CreateCommand() with { Phone = phone! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenPhoneIsTooShort()
    {
        // Arrange
        var command = CreateCommand() with
        {
            Phone = new string('1', PhoneNumber.MinimumLength - 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenPhoneIsTooLong()
    {
        // Arrange
        var command = CreateCommand() with
        {
            Phone = new string('1', PhoneNumber.MaximumLength + 1),
        };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Theory]
    [InlineData("not-a-phone")]
    [InlineData("1234567@890")]
    [InlineData("+1 (555) invalid")]
    [InlineData("   555-1234\n")]
    [InlineData("555-1234\r\n")]
    public void Validate_ShouldHaveError_WhenPhoneHasInvalidFormat(string phone)
    {
        // Arrange
        var command = CreateCommand() with { Phone = phone };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.InvalidPhoneFormat);
    }

    private static ProvisionPatientPortalAccountCommand CreateCommand() =>
        new(Guid.CreateVersion7(), "derpy@clinic.com", "555-1234");
}
