using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClaimLimitModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Claims_Student_Active",
                table: "Claims");

            migrationBuilder.AlterColumn<int>(
                name: "MaxActiveClaims",
                table: "ProgramSettings",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.CreateIndex(
                name: "UX_Claims_Student_Draft",
                table: "Claims",
                column: "StudentId",
                unique: true,
                filter: "([Status] = 'Draft') AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "UX_Claims_Student_Institution_Open",
                table: "Claims",
                columns: new[] { "StudentId", "InstitutionId" },
                unique: true,
                filter: "([Status] IN ('Draft', 'Submitted', 'Delivered', 'Acknowledged')) AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Claims_Student_Draft",
                table: "Claims");

            migrationBuilder.DropIndex(
                name: "UX_Claims_Student_Institution_Open",
                table: "Claims");

            migrationBuilder.AlterColumn<int>(
                name: "MaxActiveClaims",
                table: "ProgramSettings",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Claims_Student_Active",
                table: "Claims",
                column: "StudentId",
                unique: true,
                filter: "([Status] IN ('Draft', 'Submitted', 'Delivered', 'Acknowledged')) AND [IsDeleted] = 0");
        }
    }
}
