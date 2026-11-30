using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class RepresentacionDelProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GraphicRepresentationBy",
                schema: "dbo",
                table: "COR_ElectronicEmissionSettings",
                type: "integer",
                nullable: false,
                defaultValue: 1); // Erp: las vigencias y los documentos existentes siguen con la representación del ERP.

            migrationBuilder.AddColumn<int>(
                name: "GraphicRepresentationBy",
                schema: "dbo",
                table: "COR_ElectronicDocuments",
                type: "integer",
                nullable: false,
                defaultValue: 1); // Erp: las vigencias y los documentos existentes siguen con la representación del ERP.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GraphicRepresentationBy",
                schema: "dbo",
                table: "COR_ElectronicEmissionSettings");

            migrationBuilder.DropColumn(
                name: "GraphicRepresentationBy",
                schema: "dbo",
                table: "COR_ElectronicDocuments");
        }
    }
}
