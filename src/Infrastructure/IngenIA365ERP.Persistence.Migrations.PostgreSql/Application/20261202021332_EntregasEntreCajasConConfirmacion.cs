using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class EntregasEntreCajasConConfirmacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeliveryMovementId",
                schema: "dbo",
                table: "RCD_CashMovements",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UK_RCD_CashMovements_DeliveryMovementId",
                schema: "dbo",
                table: "RCD_CashMovements",
                column: "DeliveryMovementId",
                unique: true,
                filter: "\"IsDeleted\" = FALSE AND \"DeliveryMovementId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_RCD_CashMovements_RCD_CashMovements_DeliveryMovementId",
                schema: "dbo",
                table: "RCD_CashMovements",
                column: "DeliveryMovementId",
                principalSchema: "dbo",
                principalTable: "RCD_CashMovements",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RCD_CashMovements_RCD_CashMovements_DeliveryMovementId",
                schema: "dbo",
                table: "RCD_CashMovements");

            migrationBuilder.DropIndex(
                name: "UK_RCD_CashMovements_DeliveryMovementId",
                schema: "dbo",
                table: "RCD_CashMovements");

            migrationBuilder.DropColumn(
                name: "DeliveryMovementId",
                schema: "dbo",
                table: "RCD_CashMovements");
        }
    }
}
