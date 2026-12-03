using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <inheritdoc />
    public partial class IntegracionesDeEntradaRecaudo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UK_COR_InboundServiceMappings_Client_Code",
                schema: "dbo",
                table: "COR_InboundServiceMappings");

            migrationBuilder.AddColumn<string>(
                name: "ReceiptNumber",
                schema: "dbo",
                table: "COR_InboundTransactions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceiptPublicId",
                schema: "dbo",
                table: "COR_InboundTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "TransportServiceId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<short>(
                name: "Kind",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<int>(
                name: "MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AllowedKinds",
                schema: "dbo",
                table: "COR_InboundClients",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CollectionPaymentMeansId",
                schema: "dbo",
                table: "COR_InboundClients",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundServiceMappings_MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                column: "MiscConceptId");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundServiceMappings_Client_Kind_Code",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                columns: new[] { "InboundClientId", "Kind", "ExternalCode" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_COR_InboundServiceMappings_RCD_MiscConcepts_MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                column: "MiscConceptId",
                principalSchema: "dbo",
                principalTable: "RCD_MiscConcepts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_COR_InboundServiceMappings_RCD_MiscConcepts_MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings");

            migrationBuilder.DropIndex(
                name: "IX_COR_InboundServiceMappings_MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings");

            migrationBuilder.DropIndex(
                name: "UK_COR_InboundServiceMappings_Client_Kind_Code",
                schema: "dbo",
                table: "COR_InboundServiceMappings");

            migrationBuilder.DropColumn(
                name: "ReceiptNumber",
                schema: "dbo",
                table: "COR_InboundTransactions");

            migrationBuilder.DropColumn(
                name: "ReceiptPublicId",
                schema: "dbo",
                table: "COR_InboundTransactions");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "dbo",
                table: "COR_InboundServiceMappings");

            migrationBuilder.DropColumn(
                name: "MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings");

            migrationBuilder.DropColumn(
                name: "AllowedKinds",
                schema: "dbo",
                table: "COR_InboundClients");

            migrationBuilder.DropColumn(
                name: "CollectionPaymentMeansId",
                schema: "dbo",
                table: "COR_InboundClients");

            migrationBuilder.AlterColumn<int>(
                name: "TransportServiceId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundServiceMappings_Client_Code",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                columns: new[] { "InboundClientId", "ExternalCode" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }
    }
}
