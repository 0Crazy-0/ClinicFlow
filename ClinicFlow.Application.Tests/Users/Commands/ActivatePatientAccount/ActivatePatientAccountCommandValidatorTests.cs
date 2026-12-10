using ClinicFlow.Application.Users.Commands.ActivatePatientAccount;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Application.Tests.Users.Commands.ActivatePatientAccount;

public class ActivatePatientAccountCommandValidatorTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly ActivatePatientAccountCommandValidator _sut;

    public ActivatePatientAccountCommandValidatorTests()
    {
        _sut = new ActivatePatientAccountCommandValidator(_fakeTime);
    }

    [Fact]
    public void Validate_ShouldPass_WhenValidCommand()
    {
        // Arrange
        var command = CreateCommand();

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldFail_WhenEmailIsEmpty(string? email)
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

    [Fact]
    public void Validate_ShouldFail_WhenEmailFormatIsInvalid()
    {
        // Arrange
        var command = CreateCommand() with { Email = "not-an-email" };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void Validate_ShouldFail_WhenEmailIsTooLong()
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
    public void Validate_ShouldFail_WhenCodeIsEmpty(string? code)
    {
        // Arrange
        var command = CreateCommand() with { Code = code! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Code)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("1234abcd")]
    [InlineData("12345678\n")]
    public void Validate_ShouldFail_WhenCodeFormatIsInvalid(string code)
    {
        // Arrange
        var command = CreateCommand() with { Code = code };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Code)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void Validate_ShouldFail_WhenDateOfBirthIsDefault()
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
    public void Validate_ShouldFail_WhenDateOfBirthIsInTheFuture()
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

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldFail_WhenNewPasswordIsEmpty(string? newPassword)
    {
        // Arrange
        var command = CreateCommand() with { NewPassword = newPassword! };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.NewPassword)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldFail_WhenNewPasswordIsTooShort()
    {
        // Arrange
        var command = CreateCommand() with { NewPassword = new string('a', 7) };

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.NewPassword)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    private static ActivatePatientAccountCommand CreateCommand() =>
        new("fluttershy@equestria.com", "12345678", new DateOnly(1990, 1, 1), "StrongPass123!");
}
