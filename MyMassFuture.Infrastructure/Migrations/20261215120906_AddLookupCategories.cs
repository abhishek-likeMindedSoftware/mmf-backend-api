using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyMassFuture.Infrastructure.Migrations
{
    /// <summary>
    /// Adds LookupCategories, moves LookupValues.Category (a code) to LookupValues.LookupCategoryId (a foreign key) without
    /// losing data, and adds DocumentTemplates.PlaceholdersJson. EF's generated version dropped Category before filling the id,
    /// so the data move is written by hand (docs/mymassfuture/migrations/AddLookupCategoryId.md).
    /// </summary>
    public partial class AddLookupCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PlaceholdersJson",
                table: "DocumentTemplates",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DocumentTemplates_PlaceholdersJson_IsJson",
                table: "DocumentTemplates",
                sql: "ISJSON([PlaceholdersJson]) = 1");

            migrationBuilder.CreateTable(
                name: "LookupCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsSystem = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LookupCategories", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LookupCategories_Code",
                table: "LookupCategories",
                column: "Code",
                unique: true,
                filter: "[IsDeleted] = 0");

            // Nullable first, so every value can be pointed at its list before the column becomes required.
            migrationBuilder.AddColumn<Guid>(
                name: "LookupCategoryId",
                table: "LookupValues",
                type: "uniqueidentifier",
                nullable: true);

            MoveCategoriesToIds(migrationBuilder);

            migrationBuilder.AlterColumn<Guid>(
                name: "LookupCategoryId",
                table: "LookupValues",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "IX_LookupValues_Category_Code",
                table: "LookupValues");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "LookupValues");

            migrationBuilder.CreateIndex(
                name: "IX_LookupValues_LookupCategoryId_Code",
                table: "LookupValues",
                columns: new[] { "LookupCategoryId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_LookupValues_LookupCategories_LookupCategoryId",
                table: "LookupValues",
                column: "LookupCategoryId",
                principalTable: "LookupCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LookupValues_LookupCategories_LookupCategoryId",
                table: "LookupValues");

            migrationBuilder.DropIndex(
                name: "IX_LookupValues_LookupCategoryId_Code",
                table: "LookupValues");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "LookupValues",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE v SET v.[Category] = c.[Code]
                FROM [LookupValues] v
                INNER JOIN [LookupCategories] c ON c.[Id] = v.[LookupCategoryId];
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Category",
                table: "LookupValues",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(40)",
                oldMaxLength: 40,
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "LookupCategoryId",
                table: "LookupValues");

            migrationBuilder.CreateIndex(
                name: "IX_LookupValues_Category_Code",
                table: "LookupValues",
                columns: new[] { "Category", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.DropTable(
                name: "LookupCategories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DocumentTemplates_PlaceholdersJson_IsJson",
                table: "DocumentTemplates");

            migrationBuilder.DropColumn(
                name: "PlaceholdersJson",
                table: "DocumentTemplates");
        }

        /// <summary>Adds the lists, then points every lookup value at the live list with its old code.</summary>
        private static void MoveCategoriesToIds(MigrationBuilder migrationBuilder)
        {
            // 1. The ten lists the code knows, with the seed's names; the first five are system lists.
            migrationBuilder.Sql("""
                INSERT INTO [LookupCategories]
                    ([Id], [Code], [Name], [Description], [IsSystem], [SortOrder], [IsActive],
                     [CreatedAt], [CreatedById], [UpdatedAt], [UpdatedById], [IsDeleted], [DeletedAt], [DeletedById])
                SELECT NEWID(), k.[Code], k.[Name], NULL, k.[IsSystem], k.[SortOrder], 1,
                       SYSUTCDATETIME(), NULL, NULL, NULL, 0, NULL, NULL
                FROM (VALUES
                    (N'Priority', N'Priorities', CAST(1 AS bit), 1),
                    (N'Relationship', N'Relationships', CAST(1 AS bit), 2),
                    (N'Language', N'Languages', CAST(1 AS bit), 3),
                    (N'WithdrawReason', N'Withdraw reasons', CAST(1 AS bit), 4),
                    (N'CorrectionReason', N'Correction reasons', CAST(1 AS bit), 5),
                    (N'SupportNeeds', N'Support needs', CAST(0 AS bit), 6),
                    (N'ContactTime', N'Contact times', CAST(0 AS bit), 7),
                    (N'InterestArea', N'Interest areas', CAST(0 AS bit), 8),
                    (N'UmlOrientation', N'UMass Lowell orientation dates', CAST(0 AS bit), 9),
                    (N'CollegePriority', N'College priorities', CAST(0 AS bit), 10)
                ) AS k([Code], [Name], [IsSystem], [SortOrder])
                WHERE NOT EXISTS (SELECT 1 FROM [LookupCategories] c WHERE c.[Code] = k.[Code] AND c.[IsDeleted] = 0);
                """);

            // 2. Any other code the values use (lists added by hand): named by the code, after the highest sort order.
            migrationBuilder.Sql("""
                INSERT INTO [LookupCategories]
                    ([Id], [Code], [Name], [Description], [IsSystem], [SortOrder], [IsActive],
                     [CreatedAt], [CreatedById], [UpdatedAt], [UpdatedById], [IsDeleted], [DeletedAt], [DeletedById])
                SELECT NEWID(), u.[Category], u.[Category], NULL, CAST(0 AS bit),
                       ISNULL((SELECT MAX(c.[SortOrder]) FROM [LookupCategories] c WHERE c.[IsDeleted] = 0), 0)
                           + ROW_NUMBER() OVER (ORDER BY u.[Category]),
                       1, SYSUTCDATETIME(), NULL, NULL, NULL, 0, NULL, NULL
                FROM (SELECT DISTINCT v.[Category] FROM [LookupValues] v) AS u
                WHERE NOT EXISTS (SELECT 1 FROM [LookupCategories] c WHERE c.[Code] = u.[Category] AND c.[IsDeleted] = 0);
                """);

            // 3. Every value, deleted ones included, points at the live list with its code.
            migrationBuilder.Sql("""
                UPDATE v SET v.[LookupCategoryId] = c.[Id]
                FROM [LookupValues] v
                INNER JOIN [LookupCategories] c ON c.[Code] = v.[Category] AND c.[IsDeleted] = 0;
                """);
        }
    }
}
