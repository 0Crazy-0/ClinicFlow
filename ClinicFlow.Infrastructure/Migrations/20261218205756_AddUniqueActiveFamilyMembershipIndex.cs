using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClinicFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261218205756_AddUniqueActiveFamilyMembershipIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_FamilyMemberships_UserId_PatientId",
            table: "FamilyMemberships",
            columns: new[] { "UserId", "PatientId" },
            unique: true,
            filter: "\"Status\" = 'Active'"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_FamilyMemberships_UserId_PatientId",
            table: "FamilyMemberships"
        );
    }
}
