using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Admin
{
    /// <inheritdoc />
    public partial class CuentaPersonalDeCuenta365Admin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                schema: "dbo",
                table: "ADM_ChannelPlatformOptions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ADM_ChannelPlatformLegalTexts",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PublishedBy = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ADM_ChannelPlatformLegalTexts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_ADM_ChannelPlatformOptions_Zone_Code",
                schema: "dbo",
                table: "ADM_ChannelPlatformOptions",
                columns: new[] { "Zone", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0 AND [Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ADM_ChannelPlatformLegalTexts_PublicId",
                schema: "dbo",
                table: "ADM_ChannelPlatformLegalTexts",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ADM_ChannelPlatformLegalTexts_Kind_Version",
                schema: "dbo",
                table: "ADM_ChannelPlatformLegalTexts",
                columns: new[] { "Kind", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ADM_ChannelPlatformLegalTexts",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "UX_ADM_ChannelPlatformOptions_Zone_Code",
                schema: "dbo",
                table: "ADM_ChannelPlatformOptions");

            migrationBuilder.DropColumn(
                name: "Code",
                schema: "dbo",
                table: "ADM_ChannelPlatformOptions");
        }
    }
}
