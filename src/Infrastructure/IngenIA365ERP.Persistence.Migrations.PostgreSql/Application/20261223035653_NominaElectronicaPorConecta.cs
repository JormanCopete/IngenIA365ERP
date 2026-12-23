using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class NominaElectronicaPorConecta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PAY_ElectronicPayrollDocuments_AdjustsDocumentId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_Env_Prefix_Consecutive",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.AlterColumn<string>(
                name: "DianStatusCode",
                schema: "dbo",
                table: "PAY_ElectronicPayrollTransmissions",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2)",
                oldMaxLength: 2,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdjustmentPrefix",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConectaTenantId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayrollPrefix",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceEndpointKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkDisabilityTypeCode",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings",
                type: "character varying(1)",
                maxLength: 1,
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "NumberingRangeId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<string>(
                name: "DianStatusCode",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2)",
                oldMaxLength: 2,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContentJson",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeadAt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LeaseOwner",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaseUntil",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestJson",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RoundingDifference",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "ServiceDocumentId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceEndpointKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TransmitRequestedAt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransmitRequestedBy",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "WarningsJson",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PAY_ElectronicPayrollDocuments_NextAttempt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                column: "NextAttemptAt",
                filter: "\"NextAttemptAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_Env_Prefix_Consecutive",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                columns: new[] { "Environment", "Prefix", "Consecutive" },
                unique: true,
                filter: "\"Consecutive\" <> 0");

            migrationBuilder.CreateIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_IdempotencyKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                column: "IdempotencyKey",
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_Live",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                columns: new[] { "EmployeeId", "Year", "Month", "Environment" },
                unique: true,
                filter: "\"DocumentType\" = 102 AND \"Status\" <> 4 AND \"Status\" <> 5 AND \"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_LiveAdjustment",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                column: "AdjustsDocumentId",
                unique: true,
                filter: "\"AdjustsDocumentId\" IS NOT NULL AND \"Status\" <> 4 AND \"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_ServiceDocumentId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                column: "ServiceDocumentId",
                unique: true,
                filter: "\"ServiceDocumentId\" IS NOT NULL");

            // El arrendamiento del procesador de nómina electrónica (NombresDeArrendamiento.NominaElectronica). Sin su fila no se toma nunca.
            migrationBuilder.Sql("""
                INSERT INTO dbo."COR_BackgroundLeases" ("Name","Owner","LeaseUntil","PublicId","IsDeleted","CreatedAt","CreatedBy")
                SELECT v.name, NULL, TIMESTAMPTZ '2000-01-01 00:00:00+00', gen_random_uuid(), FALSE, now(), 'SYSTEM'
                FROM (VALUES ('payroll.electronic')) AS v(name)
                WHERE NOT EXISTS (SELECT 1 FROM dbo."COR_BackgroundLeases" l WHERE l."Name" = v.name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reversible mientras no haya documentos: con filas, la numeración propia (obligatoria antes) y el número único sin filtro no se pueden reponer.
            migrationBuilder.Sql("""DELETE FROM dbo."COR_BackgroundLeases" WHERE "Name" = 'payroll.electronic';""");

            migrationBuilder.DropIndex(
                name: "IX_PAY_ElectronicPayrollDocuments_NextAttempt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_Env_Prefix_Consecutive",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_IdempotencyKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_Live",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_LiveAdjustment",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_ServiceDocumentId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "AdjustmentPrefix",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings");

            migrationBuilder.DropColumn(
                name: "ConectaTenantId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings");

            migrationBuilder.DropColumn(
                name: "PayrollPrefix",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings");

            migrationBuilder.DropColumn(
                name: "ServiceEndpointKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings");

            migrationBuilder.DropColumn(
                name: "WorkDisabilityTypeCode",
                schema: "dbo",
                table: "PAY_ElectronicPayrollSettings");

            migrationBuilder.DropColumn(
                name: "ContentJson",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "DeadAt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "LeaseOwner",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "LeaseUntil",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "RequestJson",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "RoundingDifference",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "ServiceDocumentId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "ServiceEndpointKey",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "TransmitRequestedAt",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "TransmitRequestedBy",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.DropColumn(
                name: "WarningsJson",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments");

            migrationBuilder.AlterColumn<string>(
                name: "DianStatusCode",
                schema: "dbo",
                table: "PAY_ElectronicPayrollTransmissions",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "NumberingRangeId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "DianStatusCode",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PAY_ElectronicPayrollDocuments_AdjustsDocumentId",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                column: "AdjustsDocumentId");

            migrationBuilder.CreateIndex(
                name: "UK_PAY_ElectronicPayrollDocuments_Env_Prefix_Consecutive",
                schema: "dbo",
                table: "PAY_ElectronicPayrollDocuments",
                columns: new[] { "Environment", "Prefix", "Consecutive" },
                unique: true);
        }
    }
}
