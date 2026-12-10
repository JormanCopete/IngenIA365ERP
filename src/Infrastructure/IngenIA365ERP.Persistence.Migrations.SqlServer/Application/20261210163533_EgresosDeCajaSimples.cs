using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <inheritdoc />
    public partial class EgresosDeCajaSimples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SettledInAccounting",
                schema: "dbo",
                table: "RCD_MiscConcepts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "VatRate",
                schema: "dbo",
                table: "RCD_MiscConcepts",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupportAttachmentPublicId",
                schema: "dbo",
                table: "RCD_CashDisbursements",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VatAmount",
                schema: "dbo",
                table: "RCD_CashDisbursements",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SettledInAccounting",
                schema: "dbo",
                table: "RCD_MiscConcepts");

            migrationBuilder.DropColumn(
                name: "VatRate",
                schema: "dbo",
                table: "RCD_MiscConcepts");

            migrationBuilder.DropColumn(
                name: "SupportAttachmentPublicId",
                schema: "dbo",
                table: "RCD_CashDisbursements");

            migrationBuilder.DropColumn(
                name: "VatAmount",
                schema: "dbo",
                table: "RCD_CashDisbursements");
        }
    }
}
