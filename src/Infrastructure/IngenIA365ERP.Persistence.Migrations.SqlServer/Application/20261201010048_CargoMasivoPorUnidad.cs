using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <inheritdoc />
    public partial class CargoMasivoPorUnidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UK_LND_BulkChargeLines_Line_Person_Period",
                schema: "dbo",
                table: "LND_BulkChargeLines");

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                schema: "dbo",
                table: "LND_BulkChargeLines",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "UK_LND_BulkChargeLines_Line_Person_Period_Reference",
                schema: "dbo",
                table: "LND_BulkChargeLines",
                columns: new[] { "CreditLineId", "PersonId", "Period", "Reference" },
                unique: true,
                filter: "[HoldsPeriod] = 1 AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UK_LND_BulkChargeLines_Line_Person_Period_Reference",
                schema: "dbo",
                table: "LND_BulkChargeLines");

            migrationBuilder.DropColumn(
                name: "Reference",
                schema: "dbo",
                table: "LND_BulkChargeLines");

            migrationBuilder.CreateIndex(
                name: "UK_LND_BulkChargeLines_Line_Person_Period",
                schema: "dbo",
                table: "LND_BulkChargeLines",
                columns: new[] { "CreditLineId", "PersonId", "Period" },
                unique: true,
                filter: "[HoldsPeriod] = 1 AND [IsDeleted] = 0");
        }
    }
}
