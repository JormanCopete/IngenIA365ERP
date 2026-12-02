using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <inheritdoc />
    public partial class RecepcionDelPuntoDeVentaEnLaCajaPrincipal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PosMovementDocumentPublicId",
                schema: "dbo",
                table: "RCD_CashMovements",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UK_RCD_CashMovements_PosMovementDocumentPublicId",
                schema: "dbo",
                table: "RCD_CashMovements",
                column: "PosMovementDocumentPublicId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [PosMovementDocumentPublicId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UK_RCD_CashMovements_PosMovementDocumentPublicId",
                schema: "dbo",
                table: "RCD_CashMovements");

            migrationBuilder.DropColumn(
                name: "PosMovementDocumentPublicId",
                schema: "dbo",
                table: "RCD_CashMovements");
        }
    }
}
