using ClinicFlow.Application.Patients.Queries.PreCheckMinorPatientDuplicates;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.ValueObjects;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Application.Tests.Patients.Queries.PreCheckMinorPatientDuplicates;

public class PreCheckMinorPatientDuplicatesQueryValidatorTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly PreCheckMinorPatientDuplicatesQueryValidator _sut;

    public PreCheckMinorPatientDuplicatesQueryValidatorTests()
    {
        _sut = new PreCheckMinorPatientDuplicatesQueryValidator(_fakeTime);
    }

    [Fact]
    public void Validate_ShouldBeValid_WhenAllPropertiesAreProvidedAndValid()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Fluttershy",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Ponyville",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldBeValid_WhenSsnLast4IsNull()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Rainbow",
            "Dash",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Ponyville",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            null
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_ShouldNotHaveError_WhenSsnLast4HasValidFormat()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Sunset",
            "Shimmer",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Canterlot City",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "0000"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result.ShouldNotHaveValidationErrorFor(x => x.SsnLast4);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenFirstNameIsEmpty(string? firstName)
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            firstName!,
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Male,
            "Crazy house",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.FirstName)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenFirstNameIsTooShort()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "A",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Test house",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.FirstName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenFirstNameIsTooLong()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            new string('A', PersonName.MaximumLength + 1),
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Test house",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.FirstName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldHaveError_WhenLastNameIsEmpty(string? lastName)
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Rarity",
            lastName!,
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Boutique",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LastName)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenLastNameIsTooShort()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Twilight",
            "S",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Ponyville",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LastName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooShort);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenLastNameIsTooLong()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Discord",
            new string('A', PersonName.MaximumLength + 1),
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Crazy house",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.LastName)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenDateOfBirthIsInTheFuture()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Apple Bloom",
            "Tests",
            DateOnly.FromDateTime(_fakeTime.GetUtcNow().UtcDateTime.AddDays(1)),
            BiologicalSex.Female,
            "Sweet Apple Acres",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.DateOfBirth)
            .WithErrorMessage(DomainErrors.Validation.ValueCannotBeInFuture);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenSexAtBirthIsInvalid()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Changeling",
            "Tests",
            new DateOnly(1999, 5, 15),
            (BiologicalSex)999,
            "Changeling Kingdom",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.SexAtBirth)
            .WithErrorMessage(DomainErrors.Validation.InvalidEnumValue);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenSexAtBirthIsUnspecified()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Trixie",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Unspecified,
            "The Caravan",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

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
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Derpy",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            addressLine!,
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressLine)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressLineIsTooLong()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Princess Celestia",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            new string('A', Address.LineMaximumLength + 1),
            AddressState.California,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressLine)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressStateIsInvalid()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Princess Luna",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Moon",
            (AddressState)999,
            "90210",
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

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
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "DJ pony-3",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Ponyville",
            AddressState.California,
            postalCode!,
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressPostalCode)
            .WithErrorMessage(DomainErrors.Validation.ValueRequired);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressPostalCodeIsTooLong()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Octavia",
            "Melody",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Ponyville",
            AddressState.California,
            new string('1', Address.PostalCodeMaximumLength + 1),
            Country.UnitedStates,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.AddressPostalCode)
            .WithErrorMessage(DomainErrors.Validation.ValueTooLong);
    }

    [Fact]
    public void Validate_ShouldHaveError_WhenAddressCountryIsInvalid()
    {
        // Arrange
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Applejack",
            "Tests",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Sweet Apple Acres",
            AddressState.California,
            "90210",
            (Country)999,
            "1234"
        );

        // Act
        var result = _sut.TestValidate(query);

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
        var query = new PreCheckMinorPatientDuplicatesQuery(
            "Starlight",
            "Glimmer",
            new DateOnly(1999, 5, 15),
            BiologicalSex.Female,
            "Ponyville",
            AddressState.California,
            "90210",
            Country.UnitedStates,
            ssnLast4
        );

        // Act
        var result = _sut.TestValidate(query);

        // Assert
        result
            .ShouldHaveValidationErrorFor(x => x.SsnLast4)
            .WithErrorMessage(DomainErrors.Validation.InvalidValue);
    }
}
