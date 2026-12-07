using ClinicFlow.Application.Common.Validators;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation;
using FluentValidation.TestHelper;

namespace ClinicFlow.Application.Tests.Common.Validators;

public class PhoneValidationExtensionsTests
{
    private readonly TestPhoneValidator _sut = new();

    [Theory]
    [InlineData("1234567")]
    [InlineData("+1 (555) 123-4567")]
    [InlineData("  +1 555-123-4567  ")]
    [InlineData("12345678901234567890")]
    public void Validate_ShouldBeValid_WhenPhoneIsValid(string phone)
    {
        // Arrange
        var model = new TestPhoneModel(phone);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenPhoneIsEmpty(string? phone)
    {
        // Arrange
        var model = new TestPhoneModel(phone!);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired)
            .Only();
    }

    [Fact]
    public void Validate_ShouldHaveOnlyTooShortError_WhenPhoneIsShorterThanMinimumLength()
    {
        // Arrange
        var model = new TestPhoneModel(new string('1', PhoneNumber.MinimumLength - 1));

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort)
            .Only();
    }

    [Fact]
    public void Validate_ShouldHaveOnlyTooShortError_WhenPaddedPhoneTrimmedIsShorterThanMinimumLength()
    {
        // Arrange
        var model = new TestPhoneModel($" {new string('1', PhoneNumber.MinimumLength - 1)} ");

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort)
            .Only();
    }

    [Fact]
    public void Validate_ShouldHaveOnlyTooLongError_WhenPhoneExceedsMaximumLength()
    {
        // Arrange
        var model = new TestPhoneModel(new string('a', PhoneNumber.MaximumLength + 1));

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong)
            .Only();
    }

    [Theory]
    [InlineData("abcdefg")]
    [InlineData("123-456-789a")]
    [InlineData("1234567-")]
    [InlineData("1234567\n")]
    [InlineData("1234567\r")]
    [InlineData("1234567\r\n")]
    [InlineData("\n1234567")]
    [InlineData("\r1234567")]
    public void Validate_ShouldHaveError_WhenPhoneHasInvalidFormat(string phone)
    {
        // Arrange
        var model = new TestPhoneModel(phone);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Phone)
            .WithErrorMessage(DomainErrors.Validation.InvalidPhoneFormat)
            .Only();
    }

    private record TestPhoneModel(string Phone);

    private class TestPhoneValidator : AbstractValidator<TestPhoneModel>
    {
        public TestPhoneValidator()
        {
            RuleFor(x => x.Phone).ValidPhoneNumber();
        }
    }
}
