using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class missingMigration2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowClaimAfterWithdrawal",
                table: "ProgramSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowWithdrawal",
                table: "ProgramSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "RemindersEnabled",
                table: "ProgramSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowClaimAfterWithdrawal",
                table: "ProgramSettings");

            migrationBuilder.DropColumn(
                name: "AllowWithdrawal",
                table: "ProgramSettings");

            migrationBuilder.DropColumn(
                name: "RemindersEnabled",
                table: "ProgramSettings");
        }
    }
}
