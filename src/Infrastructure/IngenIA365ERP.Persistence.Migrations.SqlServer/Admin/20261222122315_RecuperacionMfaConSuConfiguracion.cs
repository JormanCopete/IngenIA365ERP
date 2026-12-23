using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Admin
{
    /// <summary>
    /// Da a la tabla su nombre y sus índices: la configuración existía sin registrar. Renombra, no recrea, así que las filas se quedan. Los enlaces
    /// son 32 bytes al azar y no se repiten; si un dato no cupiera o se repitiera, el motor detiene la migración entera, no recorta.
    /// </summary>
    public partial class RecuperacionMfaConSuConfiguracion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_MfaRecoveryRequests",
                schema: "dbo",
                table: "MfaRecoveryRequests");

            migrationBuilder.RenameTable(
                name: "MfaRecoveryRequests",
                schema: "dbo",
                newName: "ADM_MfaRecoveryRequests",
                newSchema: "dbo");

            migrationBuilder.AlterColumn<string>(
                name: "UpdatedBy",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "TokenHash",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                type: "varbinary(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "varbinary(max)");

            migrationBuilder.AlterColumn<string>(
                name: "DeletedBy",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CreatedBy",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "CancelTokenHash",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                type: "varbinary(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "varbinary(max)");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ADM_MfaRecoveryRequests",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_ADM_MfaRecoveryRequests_CentralUserId",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                column: "CentralUserId",
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ADM_MfaRecoveryRequests_PublicId",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ADM_MfaRecoveryRequests_CancelTokenHash",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                column: "CancelTokenHash",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "UX_ADM_MfaRecoveryRequests_TokenHash",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests",
                column: "TokenHash",
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_ADM_MfaRecoveryRequests",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests");

            migrationBuilder.DropIndex(
                name: "IX_ADM_MfaRecoveryRequests_CentralUserId",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests");

            migrationBuilder.DropIndex(
                name: "IX_ADM_MfaRecoveryRequests_PublicId",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests");

            migrationBuilder.DropIndex(
                name: "UX_ADM_MfaRecoveryRequests_CancelTokenHash",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests");

            migrationBuilder.DropIndex(
                name: "UX_ADM_MfaRecoveryRequests_TokenHash",
                schema: "dbo",
                table: "ADM_MfaRecoveryRequests");

            migrationBuilder.RenameTable(
                name: "ADM_MfaRecoveryRequests",
                schema: "dbo",
                newName: "MfaRecoveryRequests",
                newSchema: "dbo");

            migrationBuilder.AlterColumn<string>(
                name: "UpdatedBy",
                schema: "dbo",
                table: "MfaRecoveryRequests",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "TokenHash",
                schema: "dbo",
                table: "MfaRecoveryRequests",
                type: "varbinary(max)",
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "varbinary(32)",
                oldMaxLength: 32);

            migrationBuilder.AlterColumn<string>(
                name: "DeletedBy",
                schema: "dbo",
                table: "MfaRecoveryRequests",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CreatedBy",
                schema: "dbo",
                table: "MfaRecoveryRequests",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<byte[]>(
                name: "CancelTokenHash",
                schema: "dbo",
                table: "MfaRecoveryRequests",
                type: "varbinary(max)",
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "varbinary(32)",
                oldMaxLength: 32);

            migrationBuilder.AddPrimaryKey(
                name: "PK_MfaRecoveryRequests",
                schema: "dbo",
                table: "MfaRecoveryRequests",
                column: "Id");
        }
    }
}
