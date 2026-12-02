using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class ConceptosVariosConCuentaYTerceros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CrossDocumentMode",
                schema: "dbo",
                table: "RCD_MiscConcepts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // 2026-12-01: los existentes toman el modo de sus marcas (recaudo para terceros = por período; exige cruce = obligatorio).
            migrationBuilder.Sql(@"UPDATE ""dbo"".""RCD_MiscConcepts"" SET ""CrossDocumentMode"" = CASE WHEN ""CollectedForThirdParty"" THEN 2 WHEN ""RequiresCrossDocument"" THEN 1 ELSE 0 END;");

            migrationBuilder.CreateTable(
                name: "RCD_MiscConceptThirdParties",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MiscConceptId = table.Column<int>(type: "integer", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    PublicId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RCD_MiscConceptThirdParties", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RCD_MiscConceptThirdParties_COR_People_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RCD_MiscConceptThirdParties_RCD_MiscConcepts_MiscConceptId",
                        column: x => x.MiscConceptId,
                        principalSchema: "dbo",
                        principalTable: "RCD_MiscConcepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RCD_MiscConceptThirdParties_PersonId",
                schema: "dbo",
                table: "RCD_MiscConceptThirdParties",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_MiscConceptThirdParties_Concept_Person",
                schema: "dbo",
                table: "RCD_MiscConceptThirdParties",
                columns: new[] { "MiscConceptId", "PersonId" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_RCD_MiscConceptThirdParties_PublicId",
                schema: "dbo",
                table: "RCD_MiscConceptThirdParties",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RCD_MiscConceptThirdParties",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "CrossDocumentMode",
                schema: "dbo",
                table: "RCD_MiscConcepts");
        }
    }
}
