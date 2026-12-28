using AwesomeAssertions;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.ValueObjects;
using ClinicFlow.Infrastructure.IntegrationTests.Shared;
using ClinicFlow.Infrastructure.Persistence;
using ClinicFlow.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace ClinicFlow.Infrastructure.IntegrationTests.Persistence.Repositories;

public class FamilyMembershipRepositoryTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly FamilyMembershipRepository _sut = new(fixture.Context);
    private ApplicationDbContext Context => fixture.Context;

    public async ValueTask InitializeAsync()
    {
        await fixture.Respawner.ResetAsync(fixture.DbConnection);

        fixture.Context.ChangeTracker.Clear();
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task CreateAsync_ShouldAddFamilyMembershipToContext()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        // Act
        await _sut.CreateAsync(membership, TestContext.Current.CancellationToken);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Assert
        var dbResult = await Context
            .FamilyMemberships.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == membership.Id, TestContext.Current.CancellationToken);

        dbResult.Should().BeEquivalentTo(membership);
    }

    [Fact]
    public async Task CreateAsync_ShouldNotReAdd_WhenEntityIsAlreadyTracked()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        Context.Entry(membership).State = EntityState.Unchanged;

        // Act
        await _sut.CreateAsync(membership, TestContext.Current.CancellationToken);

        // Assert
        Context.Entry(membership).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnEntity_WhenExists()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetByIdAsync(membership.Id, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeEquivalentTo(membership);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetByIdAsync(nonExistentId, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnEntity_WhenMembershipIsNotActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        membership.CloseSelfMembership(_fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetByIdAsync(membership.Id, TestContext.Current.CancellationToken);

        // Assert
        result.Should().BeEquivalentTo(membership);
    }

    [Fact]
    public async Task GetUserIdByIdAsync_ShouldReturnUserId_WhenExists()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetUserIdByIdAsync(
            membership.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().Be(user.Id);
    }

    [Fact]
    public async Task GetUserIdByIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetUserIdByIdAsync(
            nonExistentId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPatientIdByIdAsync_ShouldReturnPatientId_WhenExists()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetPatientIdByIdAsync(
            membership.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().Be(patient.Id);
    }

    [Fact]
    public async Task GetPatientIdByIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetPatientIdByIdAsync(
            nonExistentId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveSelfMembershipByUserIdAsync_ShouldReturnMembership_WhenExistsAndActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveSelfMembershipByUserIdAsync(
            user.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeEquivalentTo(membership);
    }

    [Fact]
    public async Task GetActiveSelfMembershipByUserIdAsync_ShouldReturnNull_WhenMembershipIsTerminated()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        membership.CloseSelfMembership(_fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveSelfMembershipByUserIdAsync(
            user.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveSelfMembershipByUserIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetActiveSelfMembershipByUserIdAsync(
            nonExistentUserId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveSelfMembershipByUserIdAsync_ShouldReturnNull_WhenUserHasOnlyFamilyMember()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();

        // in production, a FamilyMember membership always requires the owner
        // to already have an active Self membership (enforced by PrimaryPatientRequired
        // upstream). It's created here in isolation, without the corresponding Self,
        // solely to verify that the query correctly filters by Role == Self.
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveSelfMembershipByUserIdAsync(
            user.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveSelfMembershipByPatientIdAsync_ShouldReturnMembership_WhenExistsAndActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveSelfMembershipByPatientIdAsync(
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeEquivalentTo(membership);
    }

    [Fact]
    public async Task GetActiveSelfMembershipByPatientIdAsync_ShouldReturnNull_WhenMembershipIsTerminated()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        membership.CloseSelfMembership(_fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveSelfMembershipByPatientIdAsync(
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveSelfMembershipByPatientIdAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentPatientId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetActiveSelfMembershipByPatientIdAsync(
            nonExistentPatientId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveSelfMembershipByPatientIdAsync_ShouldReturnNull_WhenPatientHasOnlyFamilyMember()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveSelfMembershipByPatientIdAsync(
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveMembershipAsync_ShouldReturnMembership_WhenExistsAndActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Spouse,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeEquivalentTo(membership);
    }

    [Fact]
    public async Task GetActiveMembershipAsync_ShouldReturnNull_WhenUserIdDoesNotMatch()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();
        var otherUser = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            ownerUser.Id,
            PatientRelationship.Spouse,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveMembershipAsync(
            otherUser.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveMembershipAsync_ShouldReturnNull_WhenPatientIdDoesNotMatch()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient1 = await CreatePatientAsync();
        var patient2 = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient1.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveMembershipAsync(
            user.Id,
            patient2.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveMembershipAsync_ShouldReturnNull_WhenMembershipIsTerminated()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        membership.Leave(FamilyMembership.MinimumAgeToLeave, _fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveMembershipAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();
        var nonExistentPatientId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetActiveMembershipAsync(
            nonExistentUserId,
            nonExistentPatientId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveOrSuspendedLegalAuthorityAsync_ShouldReturnLegalAuthority_WhenMembershipIsActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveOrSuspendedLegalAuthorityAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().Be(LegalAuthorityType.Parent);
    }

    [Fact]
    public async Task GetActiveOrSuspendedLegalAuthorityAsync_ShouldReturnLegalAuthority_WhenMembershipIsSuspended()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveOrSuspendedLegalAuthorityAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().Be(LegalAuthorityType.Parent);
    }

    [Fact]
    public async Task GetActiveOrSuspendedLegalAuthorityAsync_ShouldReturnNull_WhenUserIdDoesNotMatch()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();
        var otherUser = await CreateUserAsync();

        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            ownerUser.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveOrSuspendedLegalAuthorityAsync(
            otherUser.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveOrSuspendedLegalAuthorityAsync_ShouldReturnNull_WhenPatientIdDoesNotMatch()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var otherPatient = await CreatePatientAsync();

        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveOrSuspendedLegalAuthorityAsync(
            user.Id,
            otherPatient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveOrSuspendedLegalAuthorityAsync_ShouldReturnNull_WhenMembershipIsTerminated()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Revoke(
            user.Id,
            patientHasOwnSelfMembership: true,
            hasUpcomingAppointmentRequiringGuardianForMinor: false,
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.GetActiveOrSuspendedLegalAuthorityAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetActiveOrSuspendedLegalAuthorityAsync_ShouldReturnNull_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();
        var nonExistentPatientId = Guid.CreateVersion7();

        // Act
        var result = await _sut.GetActiveOrSuspendedLegalAuthorityAsync(
            nonExistentUserId,
            nonExistentPatientId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task HasSuspendedMembershipAsync_ShouldReturnTrue_WhenMembershipIsSuspended()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasSuspendedMembershipAsync_ShouldReturnFalse_WhenUserIdDoesNotMatch()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();
        var otherUser = await CreateUserAsync();

        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            ownerUser.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipAsync(
            otherUser.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipAsync_ShouldReturnFalse_WhenPatientIdDoesNotMatch()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();

        var otherPatient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipAsync(
            user.Id,
            otherPatient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipAsync_ShouldReturnFalse_WhenMembershipIsActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipAsync_ShouldReturnFalse_WhenMembershipIsTerminated()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Revoke(
            user.Id,
            patientHasOwnSelfMembership: true,
            hasUpcomingAppointmentRequiringGuardianForMinor: false,
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipAsync_ShouldReturnFalse_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();
        var nonExistentPatientId = Guid.CreateVersion7();

        // Act
        var result = await _sut.HasSuspendedMembershipAsync(
            nonExistentUserId,
            nonExistentPatientId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipWithAnyPatientAsync_ShouldReturnTrue_WhenGuardianHasSuspendedMembershipForAnyPatient()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipWithAnyPatientAsync(
            user.Id,
            [patient.Id],
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasSuspendedMembershipWithAnyPatientAsync_ShouldReturnFalse_WhenPatientIdsIsEmpty()
    {
        // Arrange
        var guardianUserId = Guid.CreateVersion7();

        // Act
        var result = await _sut.HasSuspendedMembershipWithAnyPatientAsync(
            guardianUserId,
            [],
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipWithAnyPatientAsync_ShouldReturnFalse_WhenUserIdDoesNotMatch()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();

        var otherUser = await CreateUserAsync();

        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            ownerUser.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipWithAnyPatientAsync(
            otherUser.Id,
            [patient.Id],
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipWithAnyPatientAsync_ShouldReturnFalse_WhenMembershipIsActive()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipWithAnyPatientAsync(
            user.Id,
            [patient.Id],
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipWithAnyPatientAsync_ShouldReturnFalse_WhenPatientIdIsNotInPatientIds()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();

        var otherPatient = await CreatePatientAsync();

        var membership = FamilyMembership.CreateMinorFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            LegalAuthorityType.Parent,
            FamilyMembership.MinimumAdultAge - 1,
            _fakeTime.GetUtcNow()
        );

        membership.Suspend(
            Guid.CreateVersion7(),
            UserRole.Admin,
            "Court order",
            _fakeTime.GetUtcNow().AddHours(1)
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasSuspendedMembershipWithAnyPatientAsync(
            user.Id,
            [otherPatient.Id],
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasSuspendedMembershipWithAnyPatientAsync_ShouldReturnFalse_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();
        var nonExistentPatientId = Guid.CreateVersion7();

        // Act
        var result = await _sut.HasSuspendedMembershipWithAnyPatientAsync(
            nonExistentUserId,
            [nonExistentPatientId],
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipByUserIdAsync_ShouldReturnTrue_WhenActiveSelfMembershipExists()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipByUserIdAsync(
            user.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasActiveSelfMembershipByUserIdAsync_ShouldReturnFalse_WhenMembershipIsClosed()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        membership.CloseSelfMembership(_fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipByUserIdAsync(
            user.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipByUserIdAsync_ShouldReturnFalse_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();

        // Act
        var result = await _sut.HasActiveSelfMembershipByUserIdAsync(
            nonExistentUserId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipByUserIdAsync_ShouldReturnFalse_WhenUserHasOnlyFamilyMember()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();

        // in production, a FamilyMember membership always requires the owner
        // to already have an active Self membership (enforced by PrimaryPatientRequired
        // upstream). It's created here in isolation, without the corresponding Self,
        // solely to verify that the query correctly filters by Role == Self.
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipByUserIdAsync(
            user.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipByPatientIdAsync_ShouldReturnTrue_WhenExists()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipByPatientIdAsync(
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasActiveSelfMembershipByPatientIdAsync_ShouldReturnFalse_WhenMembershipIsClosed()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        membership.CloseSelfMembership(_fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipByPatientIdAsync(
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveMembershipAsync_ShouldReturnTrue_WhenMatchesUserAndPatient()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Spouse,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasActiveMembershipAsync_ShouldReturnFalse_WhenUserIdDoesNotMatch()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();
        var otherUser = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            ownerUser.Id,
            PatientRelationship.Spouse,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveMembershipAsync(
            otherUser.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveMembershipAsync_ShouldReturnFalse_WhenMembershipIsTerminated()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        membership.Leave(FamilyMembership.MinimumAgeToLeave, _fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipAsync_ShouldReturnTrue_WhenActiveSelfMembershipMatchesUserAndPatient()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasActiveSelfMembershipAsync_ShouldReturnFalse_WhenMembershipRoleIsNotSelf()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateAdultFamilyMember(
            patient.Id,
            user.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipAsync_ShouldReturnFalse_WhenSelfMembershipIsClosed()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        membership.CloseSelfMembership(_fakeTime.GetUtcNow().AddHours(1));

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipAsync(
            user.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipAsync_ShouldReturnFalse_WhenUserIdDoesNotMatch()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();
        var otherUser = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(
            patient.Id,
            ownerUser.Id,
            _fakeTime.GetUtcNow()
        );

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipAsync(
            otherUser.Id,
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipAsync_ShouldReturnFalse_WhenPatientIdDoesNotMatch()
    {
        // Arrange
        var user = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var otherPatient = await CreatePatientAsync();
        var membership = FamilyMembership.CreateSelf(patient.Id, user.Id, _fakeTime.GetUtcNow());

        Context.FamilyMemberships.Add(membership);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _sut.HasActiveSelfMembershipAsync(
            user.Id,
            otherPatient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasActiveSelfMembershipAsync_ShouldReturnFalse_WhenDoesNotExist()
    {
        // Arrange
        var nonExistentUserId = Guid.CreateVersion7();
        var nonExistentPatientId = Guid.CreateVersion7();

        // Act
        var result = await _sut.HasActiveSelfMembershipAsync(
            nonExistentUserId,
            nonExistentPatientId,
            TestContext.Current.CancellationToken
        );

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task CountActiveFamilyMembersAsync_ShouldReturnCountExcludingSelf()
    {
        // Arrange
        var ownerUser = await CreateUserAsync();
        var otherUser = await CreateUserAsync();
        var patientSelf = await CreatePatientAsync();
        var patientChild = await CreatePatientAsync();
        var patientSpouse = await CreatePatientAsync();
        var patientOtherChild = await CreatePatientAsync();
        var now = _fakeTime.GetUtcNow();

        var selfMembership = FamilyMembership.CreateSelf(patientSelf.Id, ownerUser.Id, now);
        Context.FamilyMemberships.Add(selfMembership);

        var childMembership = FamilyMembership.CreateAdultFamilyMember(
            patientChild.Id,
            ownerUser.Id,
            PatientRelationship.Parent,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            now
        );
        Context.FamilyMemberships.Add(childMembership);

        var spouseMembership = FamilyMembership.CreateAdultFamilyMember(
            patientSpouse.Id,
            ownerUser.Id,
            PatientRelationship.Spouse,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            now
        );
        Context.FamilyMemberships.Add(spouseMembership);

        var otherChildMembership = FamilyMembership.CreateAdultFamilyMember(
            patientOtherChild.Id,
            otherUser.Id,
            PatientRelationship.Sibling,
            FamilyMembershipAccessLevel.Full,
            FamilyMembership.MinimumAdultAge,
            now
        );
        Context.FamilyMemberships.Add(otherChildMembership);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var count = await _sut.CountActiveFamilyMembersAsync(
            ownerUser.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        count.Should().Be(2);
    }

    [Fact]
    public async Task GetHistoryByPatientIdAsync_ShouldReturnAllMembershipsForPatient()
    {
        // Arrange
        var user1 = await CreateUserAsync();
        var user2 = await CreateUserAsync();
        var patient = await CreatePatientAsync();
        var startTime = _fakeTime.GetUtcNow();

        var oldMembership = FamilyMembership.CreateSelf(patient.Id, user1.Id, startTime);

        oldMembership.CloseSelfMembership(startTime.AddDays(1));

        Context.FamilyMemberships.Add(oldMembership);

        var newMembership = FamilyMembership.CreateSelf(patient.Id, user2.Id, startTime.AddDays(2));

        Context.FamilyMemberships.Add(newMembership);

        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var history = await _sut.GetHistoryByPatientIdAsync(
            patient.Id,
            TestContext.Current.CancellationToken
        );

        // Assert
        history
            .Should()
            .BeEquivalentTo([newMembership, oldMembership], options =>
                options.WithStrictOrdering()
            );
    }

    private async Task<User> CreateUserAsync()
    {
        var email = EmailAddress.Create($"{Guid.CreateVersion7()}@clinic.com");
        var phone = PhoneNumber.Create($"+1555{Random.Shared.Next(1000000, 9999999)}");
        var user = User.CreatePending(email, phone);

        Context.Users.Add(user);

        await Context.SaveChangesAsync();

        return user;
    }

    private async Task<Patient> CreatePatientAsync()
    {
        var patient = Patient.CreateProfile(
            PersonName.Create("Patient", null, "Patient"),
            new DateOnly(1990, 1, 1),
            BiologicalSex.Male,
            Address.Create(
                "123 Main Street",
                AddressState.California,
                "90210",
                Country.UnitedStates
            ),
            _fakeTime.GetLocalNow().DateTime
        );

        patient.UpdateMedicalProfile(BloodType.Create("O+"), "None", "None");
        patient.UpdateEmergencyContact(
            EmergencyContact.Create("Contact", null, "Contact", "555-9999")
        );

        Context.Patients.Add(patient);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return patient;
    }
}
