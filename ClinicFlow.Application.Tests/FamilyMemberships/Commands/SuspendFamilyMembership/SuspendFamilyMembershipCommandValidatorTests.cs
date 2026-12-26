using ClinicFlow.Application.FamilyMemberships.Commands.SuspendFamilyMembership;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using FluentValidation.TestHelper;

namespace ClinicFlow.Application.Tests.FamilyMemberships.Commands.SuspendFamilyMembership;

public class SuspendFamilyMembershipCommandValidatorTests
{
    private readonly SuspendFamilyMembershipCommandValidator _sut = new();

    [Fact]
    public void Validate_ShouldBeValid_WhenAllPropertiesAreProvidedAndValid()
    {
        // Arrange
        var command = new SuspendFamilyMembershipCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Court order"
        );

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenMembershipIdIsEmpty()
    {
        // Arrange
        var command = new SuspendFamilyMembershipCommand(
            Guid.Empty,
            Guid.CreateVersion7(),
            "Court order"
        );

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.MembershipId)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenInitiatorUserIdIsEmpty()
    {
        // Arrange
        var command = new SuspendFamilyMembershipCommand(
            Guid.CreateVersion7(),
            Guid.Empty,
            "Court order"
        );

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.InitiatorUserId)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenReasonIsEmptyOrWhiteSpace(string? reason)
    {
        // Arrange
        var command = new SuspendFamilyMembershipCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            reason!
        );

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenReasonExceedsMaximumLength()
    {
        // Arrange
        var command = new SuspendFamilyMembershipCommand(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new string('a', FamilyMembership.MaxSuspensionReasonLength + 1)
        );

        // Act
        var result = _sut.TestValidate(command);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.Reason)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }
}
