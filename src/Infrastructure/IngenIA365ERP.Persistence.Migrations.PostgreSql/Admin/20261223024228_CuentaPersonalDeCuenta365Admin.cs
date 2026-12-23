using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Admin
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
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ADM_ChannelPlatformLegalTexts",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PublishedBy = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    PublicId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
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
                filter: "\"IsDeleted\" = FALSE AND \"Code\" IS NOT NULL");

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
