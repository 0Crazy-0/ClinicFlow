using ClinicFlow.Application.Common.Validators;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation;
using FluentValidation.TestHelper;

namespace ClinicFlow.Application.Tests.Common.Validators;

public class EmailValidationExtensionsTests
{
    private readonly TestEmailValidator _sut = new();

    [Theory]
    [InlineData("user@example.com")]
    [InlineData("  user@example.com  ")]
    [InlineData("first.last+tag@sub.domain.org")]
    public void Validate_ShouldBeValid_WhenEmailIsValid(string email)
    {
        // Arrange
        var model = new TestEmailModel(email);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldBeValid_WhenEmailIsAtMaximumLength()
    {
        // Arrange
        var domain = "@example.com";
        var email = new string('a', EmailAddress.MaximumLength - domain.Length) + domain;
        var model = new TestEmailModel(email);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenEmailIsEmpty(string? email)
    {
        // Arrange
        var model = new TestEmailModel(email!);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired)
            .Only();
    }

    [Fact]
    public void Validate_ShouldHaveOnlyTooLongError_WhenEmailExceedsMaximumLength()
    {
        // Arrange
        var model = new TestEmailModel(new string('a', EmailAddress.MaximumLength + 1));

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong)
            .Only();
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("@example.com")]
    [InlineData("user@.com")]
    [InlineData("user@example.")]
    [InlineData("user @example.com")]
    [InlineData("user@ example.com")]
    [InlineData("user@example .com")]
    [InlineData("user@example.com\n")]
    [InlineData("user@example.com\r")]
    [InlineData("user@example.com\r\n")]
    [InlineData("\nuser@example.com")]
    [InlineData("\ruser@example.com")]
    public void Validate_ShouldHaveError_WhenEmailHasInvalidFormat(string email)
    {
        // Arrange
        var model = new TestEmailModel(email);

        // Act
        var result = _sut.TestValidate(model);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue)
            .Only();
    }

    private record TestEmailModel(string Email);

    private class TestEmailValidator : AbstractValidator<TestEmailModel>
    {
        public TestEmailValidator()
        {
            RuleFor(x => x.Email).ValidEmailAddress();
        }
    }
}
