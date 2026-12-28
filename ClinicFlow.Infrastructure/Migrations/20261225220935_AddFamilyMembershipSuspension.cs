using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261225220935_AddFamilyMembershipSuspension : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_FamilyMemberships_UserId_PatientId",
            table: "FamilyMemberships"
        );

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "SuspendedAt",
            table: "FamilyMemberships",
            type: "timestamp with time zone",
            nullable: true
        );

        migrationBuilder.AddColumn<Guid>(
            name: "SuspendedByUserId",
            table: "FamilyMemberships",
            type: "uuid",
            nullable: true
        );

        migrationBuilder.AddColumn<string>(
            name: "SuspensionReason",
            table: "FamilyMemberships",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_FamilyMemberships_UserId_PatientId",
            table: "FamilyMemberships",
            columns: new[] { "UserId", "PatientId" },
            unique: true,
            filter: "\"Status\" IN ('Active', 'Suspended')"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_FamilyMemberships_UserId_PatientId",
            table: "FamilyMemberships"
        );

        migrationBuilder.DropColumn(name: "SuspendedAt", table: "FamilyMemberships");

        migrationBuilder.DropColumn(name: "SuspendedByUserId", table: "FamilyMemberships");

        migrationBuilder.DropColumn(name: "SuspensionReason", table: "FamilyMemberships");

        migrationBuilder.CreateIndex(
            name: "IX_FamilyMemberships_UserId_PatientId",
            table: "FamilyMemberships",
            columns: new[] { "UserId", "PatientId" },
            unique: true,
            filter: "\"Status\" = 'Active'"
        );
    }
}
