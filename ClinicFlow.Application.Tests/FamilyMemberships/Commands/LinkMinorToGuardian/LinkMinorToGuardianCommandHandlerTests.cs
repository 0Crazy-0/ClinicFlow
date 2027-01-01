using AwesomeAssertions;
using ClinicFlow.Application.FamilyMemberships.Commands.LinkMinorToGuardian;
using ClinicFlow.Application.Interfaces;
using ClinicFlow.Domain.Common;
using ClinicFlow.Domain.Entities;
using ClinicFlow.Domain.Enums;
using ClinicFlow.Domain.Events.FamilyMemberships;
using ClinicFlow.Domain.Exceptions.Base;
using ClinicFlow.Domain.Exceptions.Patients;
using ClinicFlow.Domain.Interfaces;
using ClinicFlow.Domain.Interfaces.Repositories;
using ClinicFlow.Domain.Services;
using ClinicFlow.Domain.Services.Contexts.Registration;
using ClinicFlow.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ClinicFlow.Application.Tests.FamilyMemberships.Commands.LinkMinorToGuardian;

public class LinkMinorToGuardianCommandHandlerTests
{
    private readonly FakeTimeProvider _fakeTime = new();
    private readonly Mock<IPatientRepository> _patientRepositoryMock = new();
    private readonly Mock<IFamilyMembershipRepository> _familyMembershipRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ICurrentUserService> _currentUserServiceMock = new();
    private readonly LinkMinorToGuardianCommandHandler _sut;

    public LinkMinorToGuardianCommandHandlerTests()
    {
        _unitOfWorkMock
            .Setup(x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (Guid _, Func<CancellationToken, Task> operation, CancellationToken ct) =>
                    operation(ct)
            );

        _sut = new LinkMinorToGuardianCommandHandler(
            _fakeTime,
            _patientRepositoryMock.Object,
            _familyMembershipRepositoryMock.Object,
            _currentUserServiceMock.Object,
            _unitOfWorkMock.Object
        );
    }

    [Fact]
    public async Task Handle_ShouldLinkMinorToGuardianAndSaveChanges_WhenValidCommand()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var minorPatient = CreateMinorPatient();
        var guardianPatient = CreateGuardianPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            guardianUserId
        );

        var command = CreateCommand(minorPatient.Id, guardianUserId);

        FamilyMembership? capturedMembership = null;

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(14);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        var otherCandidateId = Guid.CreateVersion7();
        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    minorPatient.FullName.SearchName,
                    minorPatient.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                CreateDuplicateCandidate(minorPatient.Id, minorPatient),
                CreateDuplicateCandidate(otherCandidateId, minorPatient),
            ]);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasSuspendedMembershipWithAnyPatientAsync(
                    command.GuardianUserId,
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _familyMembershipRepositoryMock
            .Setup(x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()))
            .Callback<FamilyMembership, CancellationToken>((m, _) => capturedMembership = m);

        // Act
        await _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        capturedMembership.Should().NotBeNull();
        capturedMembership.PatientId.Should().Be(minorPatient.Id);
        capturedMembership.UserId.Should().Be(command.GuardianUserId);
        capturedMembership.Role.Should().Be(command.Relationship);
        capturedMembership.LegalAuthority.Should().Be(command.LegalAuthority);
        capturedMembership.AccessLevel.Should().Be(FamilyMembershipAccessLevel.Full);

        var linkedEvent = capturedMembership
            .DomainEvents.OfType<MinorLinkedToGuardianEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        linkedEvent.ReceptionistUserId.Should().Be(requesterUserId);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    command.GuardianUserId,
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    minorPatient.FullName.SearchName,
                    minorPatient.DateOfBirth,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasSuspendedMembershipWithAnyPatientAsync(
                    command.GuardianUserId,
                    It.Is<IReadOnlyCollection<Guid>>(ids =>
                        ids.Count == 1 && ids.Contains(otherCandidateId)
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenMinorPatientDoesNotExist()
    {
        // Arrange
        var command = CreateCommand(Guid.CreateVersion7(), Guid.CreateVersion7());

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Patient?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Patient));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );

        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowPrimaryPatientRequiredException_WhenGuardianSelfMembershipDoesNotExist()
    {
        // Arrange
        var minorPatient = CreateMinorPatient();
        var command = CreateCommand(minorPatient.Id, Guid.CreateVersion7());

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((FamilyMembership?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<PrimaryPatientRequiredException>()
            .WithMessage(DomainErrors.Patient.PrimaryPatientRequired);
        exceptionAssertion.Which.UserId.Should().Be(command.GuardianUserId);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowEntityNotFoundException_WhenGuardianPatientDoesNotExist()
    {
        // Arrange
        var minorPatient = CreateMinorPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            Guid.CreateVersion7(),
            guardianUserId
        );
        var command = CreateCommand(minorPatient.Id, guardianUserId);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Patient?)null);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        var exceptionAssertion = await act.Should()
            .ThrowAsync<EntityNotFoundException>()
            .WithMessage(DomainErrors.General.NotFound);
        exceptionAssertion.Which.EntityName.Should().Be(nameof(Patient));

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _patientRepositoryMock.Verify(
            x => x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenMinorAlreadyHasActiveMembership()
    {
        // Arrange
        var minorPatient = CreateMinorPatient();
        var guardianPatient = CreateGuardianPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            guardianUserId
        );
        var command = CreateCommand(minorPatient.Id, guardianUserId);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.PatientAlreadyHasActiveMembership);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenMinorHasSuspendedMembership()
    {
        // Arrange
        var minorPatient = CreateMinorPatient();
        var guardianPatient = CreateGuardianPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            guardianUserId
        );

        var command = CreateCommand(minorPatient.Id, guardianUserId);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasSuspendedMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.Suspended);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasSuspendedMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowBusinessRuleValidationException_WhenSuspendedMembershipExistsForCandidate()
    {
        // Arrange
        var minorPatient = CreateMinorPatient();
        var guardianPatient = CreateGuardianPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            guardianUserId
        );

        var command = CreateCommand(minorPatient.Id, guardianUserId);
        var candidateId = Guid.CreateVersion7();

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasSuspendedMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    minorPatient.FullName.SearchName,
                    minorPatient.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([CreateDuplicateCandidate(candidateId, minorPatient)]);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasSuspendedMembershipWithAnyPatientAsync(
                    command.GuardianUserId,
                    It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<BusinessRuleValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.SuspendedDuplicateCandidate);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x =>
                x.HasSuspendedMembershipWithAnyPatientAsync(
                    command.GuardianUserId,
                    It.Is<IReadOnlyCollection<Guid>>(ids =>
                        ids.Count == 1 && ids.Contains(candidateId)
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenMaxActiveFamilyMembersExceeded()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var minorPatient = CreateMinorPatient();
        var guardianPatient = CreateGuardianPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            guardianUserId
        );
        var command = CreateCommand(minorPatient.Id, guardianUserId);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(minorPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(MinorFamilyLinkService.MaxActiveFamilyMembers);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    minorPatient.FullName.SearchName,
                    minorPatient.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.FamilyMembership.MaxActiveFamilyMembersExceeded);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldThrowDomainValidationException_WhenMinorPatientIsAdult()
    {
        // Arrange
        var requesterUserId = Guid.CreateVersion7();

        _currentUserServiceMock.Setup(x => x.UserId).Returns(requesterUserId);

        var adultPatient = CreateGuardianPatient();
        var guardianPatient = CreateGuardianPatient();
        var guardianUserId = Guid.CreateVersion7();
        var guardianSelfMembership = CreateGuardianSelfMembership(
            guardianPatient.Id,
            guardianUserId
        );
        var command = CreateCommand(adultPatient.Id, guardianUserId);

        _patientRepositoryMock
            .Setup(x => x.GetByIdAsync(command.MinorPatientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(adultPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.GetActiveSelfMembershipByUserIdAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(guardianSelfMembership);

        _patientRepositoryMock
            .Setup(x =>
                x.GetByIdAsync(guardianSelfMembership.PatientId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(guardianPatient);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.CountActiveFamilyMembersAsync(
                    command.GuardianUserId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(1);

        _familyMembershipRepositoryMock
            .Setup(x =>
                x.HasActiveMembershipAsync(
                    command.GuardianUserId,
                    command.MinorPatientId,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);

        _patientRepositoryMock
            .Setup(x =>
                x.GetFuzzyMatchesBySearchNameAsync(
                    adultPatient.FullName.SearchName,
                    adultPatient.DateOfBirth,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);

        // Act
        var act = () => _sut.Handle(command, TestContext.Current.CancellationToken);

        // Assert
        await act.Should()
            .ThrowAsync<DomainValidationException>()
            .WithMessage(DomainErrors.PatientRegistration.MinorRequired);

        _unitOfWorkMock.Verify(
            x =>
                x.ExecuteWithLockAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Func<CancellationToken, Task>>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _familyMembershipRepositoryMock.Verify(
            x => x.CreateAsync(It.IsAny<FamilyMembership>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static LinkMinorToGuardianCommand CreateCommand(
        Guid minorPatientId,
        Guid guardianUserId
    ) => new(minorPatientId, guardianUserId, PatientRelationship.Parent, LegalAuthorityType.Parent);

    private Patient CreateMinorPatient() =>
        Patient.CreateProfile(
            PersonName.Create("Spike", null, "Test"),
            new DateOnly(1990, 3, 20),
            BiologicalSex.Male,
            Address.Create("ponyville", AddressState.California, "90210", Country.UnitedStates),
            _fakeTime.GetUtcNow().UtcDateTime
        );

    private Patient CreateGuardianPatient() =>
        Patient.CreateProfile(
            PersonName.Create("Twilight", null, "Sparkle"),
            new DateOnly(1975, 3, 20),
            BiologicalSex.Female,
            Address.Create("ponyville", AddressState.California, "90210", Country.UnitedStates),
            _fakeTime.GetUtcNow().UtcDateTime
        );

    private FamilyMembership CreateGuardianSelfMembership(Guid patientId, Guid userId) =>
        FamilyMembership.CreateSelf(patientId, userId, _fakeTime.GetUtcNow().UtcDateTime);

    private static PatientDuplicateCandidate CreateDuplicateCandidate(
        Guid patientId,
        Patient patient
    ) =>
        new()
        {
            PatientId = patientId,
            FullName = patient.FullName,
            DateOfBirth = patient.DateOfBirth,
            SexAtBirth = patient.SexAtBirth,
            HomeAddress = patient.HomeAddress,
        };
}
