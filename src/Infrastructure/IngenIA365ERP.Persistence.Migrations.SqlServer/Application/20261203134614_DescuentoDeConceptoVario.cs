using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <inheritdoc />
    public partial class DescuentoDeConceptoVario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ConceptDiscount",
                schema: "dbo",
                table: "RCD_ReceiptApplications",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ConceptDiscountFraction",
                schema: "dbo",
                table: "RCD_ReceiptApplications",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConceptDiscountOptionCode",
                schema: "dbo",
                table: "RCD_ReceiptApplications",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RCD_MiscConceptDiscountOptions",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MiscConceptId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Fraction = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    OnlyAssociates = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RCD_MiscConceptDiscountOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RCD_MiscConceptDiscountOptions_RCD_MiscConcepts_MiscConceptId",
                        column: x => x.MiscConceptId,
                        principalSchema: "dbo",
                        principalTable: "RCD_MiscConcepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UK_RCD_MiscConceptDiscountOptions_Concept_Code_ValidFrom",
                schema: "dbo",
                table: "RCD_MiscConceptDiscountOptions",
                columns: new[] { "MiscConceptId", "Code", "ValidFrom" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_MiscConceptDiscountOptions_PublicId",
                schema: "dbo",
                table: "RCD_MiscConceptDiscountOptions",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RCD_MiscConceptDiscountOptions",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "ConceptDiscount",
                schema: "dbo",
                table: "RCD_ReceiptApplications");

            migrationBuilder.DropColumn(
                name: "ConceptDiscountFraction",
                schema: "dbo",
                table: "RCD_ReceiptApplications");

            migrationBuilder.DropColumn(
                name: "ConceptDiscountOptionCode",
                schema: "dbo",
                table: "RCD_ReceiptApplications");
        }
    }
}
