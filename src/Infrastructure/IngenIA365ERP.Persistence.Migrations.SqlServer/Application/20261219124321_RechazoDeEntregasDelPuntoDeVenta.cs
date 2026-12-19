using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <summary>
    /// 2026-12-19, Caja.RechazoDeEntregasDelPuntoDeVenta (aditiva): la tabla RCD_PosDeliveryRejections, el faltante del cajero sin linea de arqueo
    /// (CashCountLineId pasa a nulo, con BranchId y PosDeliveryRejectionId) y el retiro del punto de venta que vuelve a su caja (ReturnRequestedAt,
    /// ReturnDocumentId). La reversa vuelve CashCountLineId a obligatorio: falla si ya hay faltantes de entregas rechazadas.
    /// </summary>
    public partial class RechazoDeEntregasDelPuntoDeVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UK_RCD_CashierReceivables_CashCountLineId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.AlterColumn<int>(
                name: "CashCountLineId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "BranchId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PosDeliveryRejectionId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReturnDocumentId",
                schema: "dbo",
                table: "INV_CashMovementDetails",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReturnRequestedAt",
                schema: "dbo",
                table: "INV_CashMovementDetails",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RCD_PosDeliveryRejections",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PosMovementDocumentPublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PosMovementNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    PosCashierUserId = table.Column<int>(type: "int", nullable: false),
                    CashSessionId = table.Column<int>(type: "int", nullable: true),
                    VaultMovementId = table.Column<int>(type: "int", nullable: true),
                    RejectedByUserId = table.Column<int>(type: "int", nullable: false),
                    RejectedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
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
                    table.PrimaryKey("PK_RCD_PosDeliveryRejections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RCD_PosDeliveryRejections_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RCD_PosDeliveryRejections_RCD_CashSessions_CashSessionId",
                        column: x => x.CashSessionId,
                        principalSchema: "dbo",
                        principalTable: "RCD_CashSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RCD_PosDeliveryRejections_RCD_VaultMovements_VaultMovementId",
                        column: x => x.VaultMovementId,
                        principalSchema: "dbo",
                        principalTable: "RCD_VaultMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RCD_PosDeliveryRejections_SEC_Users_PosCashierUserId",
                        column: x => x.PosCashierUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RCD_PosDeliveryRejections_SEC_Users_RejectedByUserId",
                        column: x => x.RejectedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RCD_CashierReceivables_BranchId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_CashierReceivables_CashCountLineId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                column: "CashCountLineId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [CashCountLineId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_CashierReceivables_PosDeliveryRejectionId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                column: "PosDeliveryRejectionId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [PosDeliveryRejectionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_INV_CashMovementDetails_ReturnDocumentId",
                schema: "dbo",
                table: "INV_CashMovementDetails",
                column: "ReturnDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_INV_CashMovementDetails_ReturnRequestedAt",
                schema: "dbo",
                table: "INV_CashMovementDetails",
                column: "ReturnRequestedAt",
                filter: "[ReturnRequestedAt] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RCD_PosDeliveryRejections_BranchId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_RCD_PosDeliveryRejections_CashSessionId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "CashSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_RCD_PosDeliveryRejections_PosCashierUserId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "PosCashierUserId");

            migrationBuilder.CreateIndex(
                name: "IX_RCD_PosDeliveryRejections_RejectedByUserId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "RejectedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_RCD_PosDeliveryRejections_VaultMovementId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "VaultMovementId");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_PosDeliveryRejections_PosMovementDocumentPublicId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "PosMovementDocumentPublicId",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_PosDeliveryRejections_PublicId",
                schema: "dbo",
                table: "RCD_PosDeliveryRejections",
                column: "PublicId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_INV_CashMovementDetails_INV_Documents_ReturnDocumentId",
                schema: "dbo",
                table: "INV_CashMovementDetails",
                column: "ReturnDocumentId",
                principalSchema: "dbo",
                principalTable: "INV_Documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RCD_CashierReceivables_COR_Branches_BranchId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                column: "BranchId",
                principalSchema: "dbo",
                principalTable: "COR_Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RCD_CashierReceivables_RCD_PosDeliveryRejections_PosDeliveryRejectionId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                column: "PosDeliveryRejectionId",
                principalSchema: "dbo",
                principalTable: "RCD_PosDeliveryRejections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_INV_CashMovementDetails_INV_Documents_ReturnDocumentId",
                schema: "dbo",
                table: "INV_CashMovementDetails");

            migrationBuilder.DropForeignKey(
                name: "FK_RCD_CashierReceivables_COR_Branches_BranchId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropForeignKey(
                name: "FK_RCD_CashierReceivables_RCD_PosDeliveryRejections_PosDeliveryRejectionId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropTable(
                name: "RCD_PosDeliveryRejections",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_RCD_CashierReceivables_BranchId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropIndex(
                name: "UK_RCD_CashierReceivables_CashCountLineId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropIndex(
                name: "UK_RCD_CashierReceivables_PosDeliveryRejectionId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropIndex(
                name: "IX_INV_CashMovementDetails_ReturnDocumentId",
                schema: "dbo",
                table: "INV_CashMovementDetails");

            migrationBuilder.DropIndex(
                name: "IX_INV_CashMovementDetails_ReturnRequestedAt",
                schema: "dbo",
                table: "INV_CashMovementDetails");

            migrationBuilder.DropColumn(
                name: "BranchId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropColumn(
                name: "PosDeliveryRejectionId",
                schema: "dbo",
                table: "RCD_CashierReceivables");

            migrationBuilder.DropColumn(
                name: "ReturnDocumentId",
                schema: "dbo",
                table: "INV_CashMovementDetails");

            migrationBuilder.DropColumn(
                name: "ReturnRequestedAt",
                schema: "dbo",
                table: "INV_CashMovementDetails");

            migrationBuilder.AlterColumn<int>(
                name: "CashCountLineId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UK_RCD_CashierReceivables_CashCountLineId",
                schema: "dbo",
                table: "RCD_CashierReceivables",
                column: "CashCountLineId",
                unique: true,
                filter: "[IsDeleted] = 0");
        }
    }
}
