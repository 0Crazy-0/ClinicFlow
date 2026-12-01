using AwesomeAssertions;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Contexts.FamilyMembershipManagement;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Domain.Tests.Services;

public class FamilyMembershipAccessAuthorizationServiceTests
{
    private readonly FakeTimeProvider _fakeTime = new();

    [Fact]
    public void CanManageFamilyMembership_ShouldReturnFalse_WhenRequesterModifiesOwnMembership()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var context = CreateContext(
            yearsOld: 30,
            patientsSelf: true,
            requesterUserId: userId,
            targetUserId: userId
        );

        // Act
        var result = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(context);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void CanManageFamilyMembership_ShouldReturnFalse_WhenPatientIsMinorAndRequesterIsPatientsSelf()
    {
        // Arrange
        // 15 years old: old enough to hold a self membership (MinimumSelfAge is 12)
        // but still a minor, so management stays disabled.
        var context = CreateContext(
            yearsOld: 15,
            patientsSelf: true,
            requesterUserId: Guid.CreateVersion7(),
            targetUserId: Guid.CreateVersion7()
        );

        // Act
        var result = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(context);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void CanManageFamilyMembership_ShouldReturnFalse_WhenPatientIsMinorAndRequesterIsNotPatientsSelf()
    {
        // Arrange
        var context = CreateContext(
            yearsOld: 10,
            patientsSelf: false,
            requesterUserId: Guid.CreateVersion7(),
            targetUserId: Guid.CreateVersion7()
        );

        // Act
        var result = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(context);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void CanManageFamilyMembership_ShouldReturnTrue_WhenPatientIsAdultAndRequesterIsPatientsSelf()
    {
        // Arrange
        var context = CreateContext(
            yearsOld: 67,
            patientsSelf: true,
            requesterUserId: Guid.CreateVersion7(),
            targetUserId: Guid.CreateVersion7()
        );

        // Act
        var result = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(context);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void CanManageFamilyMembership_ShouldReturnFalse_WhenPatientIsAdultAndRequesterIsNotPatientsSelf()
    {
        // Arrange
        var context = CreateContext(
            yearsOld: 30,
            patientsSelf: false,
            requesterUserId: Guid.CreateVersion7(),
            targetUserId: Guid.CreateVersion7()
        );

        // Act
        var result = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(context);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void CanManageFamilyMembership_ShouldTreatPatientAsAdult_WhenPatientIsExactlyEighteenYearsOld()
    {
        // Arrange
        var context = CreateContext(
            yearsOld: 18,
            patientsSelf: true,
            requesterUserId: Guid.CreateVersion7(),
            targetUserId: Guid.CreateVersion7()
        );

        // Act
        var result = FamilyMembershipAccessAuthorizationService.CanManageFamilyMembership(context);

        // Assert
        result.Should().BeTrue();
    }

    private FamilyMembershipManagementAuthorizationContext CreateContext(
        int yearsOld,
        bool patientsSelf,
        Guid requesterUserId,
        Guid targetUserId
    )
    {
        var referenceTime = _fakeTime.GetUtcNow();

        var patient = Patient.CreateProfile(
            PersonName.Create("John", null, "Doe"),
            DateOnly.FromDateTime(referenceTime.DateTime.AddYears(-yearsOld)),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            referenceTime.DateTime
        );

        return new FamilyMembershipManagementAuthorizationContext
        {
            TargetPatient = patient,
            ReferenceTime = referenceTime,
            RequesterUserId = requesterUserId,
            TargetUserId = targetUserId,
            RequesterIsPatientsSelf = patientsSelf,
        };
    }
}
