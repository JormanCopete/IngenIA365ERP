using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class GiroATerceroPorPagar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AsPayable",
                schema: "dbo",
                table: "LND_DisbursementOrders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ThirdPartyPaymentAsPayable",
                schema: "dbo",
                table: "LND_CreditLines",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AsPayable",
                schema: "dbo",
                table: "LND_DisbursementOrders");

            migrationBuilder.DropColumn(
                name: "ThirdPartyPaymentAsPayable",
                schema: "dbo",
                table: "LND_CreditLines");
        }
    }
}
