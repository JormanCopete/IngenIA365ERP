using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class NotasDeAjusteDeCartera : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AJU_AdjustmentReasons",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProposedAccountId = table.Column<int>(type: "integer", nullable: true),
                    RequiresSupport = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_AJU_AdjustmentReasons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentReasons_ACC_ChartOfAccounts_ProposedAccountId",
                        column: x => x.ProposedAccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AJU_AdjustmentNotes",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ValueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: false),
                    ReasonId = table.Column<int>(type: "integer", nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SupportAttachmentPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreparedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ContentSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LineCount = table.Column<int>(type: "integer", nullable: false),
                    ApprovalRequestPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedByUserId = table.Column<int>(type: "integer", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ApprovedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ApprovedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovalMethod = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    AppliedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AccountingDocumentPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    VoucherNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    VoidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    VoidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VoidDate = table.Column<DateOnly>(type: "date", nullable: true),
                    VoidAccountingDocumentPublicId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_AJU_AdjustmentNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNotes_AJU_AdjustmentReasons_ReasonId",
                        column: x => x.ReasonId,
                        principalSchema: "dbo",
                        principalTable: "AJU_AdjustmentReasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNotes_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNotes_SEC_Users_ApprovedByUserId",
                        column: x => x.ApprovedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNotes_SEC_Users_PreparedByUserId",
                        column: x => x.PreparedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNotes_SEC_Users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNotes_SEC_Users_VoidedByUserId",
                        column: x => x.VoidedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AJU_AdjustmentNoteLines",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NoteId = table.Column<int>(type: "integer", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Operation = table.Column<int>(type: "integer", nullable: false),
                    ProductPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    MiscConceptId = table.Column<int>(type: "integer", nullable: true),
                    LoanModality = table.Column<int>(type: "integer", nullable: true),
                    AccountModality = table.Column<int>(type: "integer", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    AccountId = table.Column<int>(type: "integer", nullable: true),
                    ThirdPartyPersonId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    AccountBranchId = table.Column<int>(type: "integer", nullable: true),
                    CrossDocument = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Detail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReceiptPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CreditBalancePublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreditBalanceMovementPublicId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_AJU_AdjustmentNoteLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_AJU_AdjustmentNotes_NoteId",
                        column: x => x.NoteId,
                        principalSchema: "dbo",
                        principalTable: "AJU_AdjustmentNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_COR_Branches_AccountBranchId",
                        column: x => x.AccountBranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_COR_People_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_COR_People_ThirdPartyPersonId",
                        column: x => x.ThirdPartyPersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AJU_AdjustmentNoteLines_RCD_MiscConcepts_MiscConceptId",
                        column: x => x.MiscConceptId,
                        principalSchema: "dbo",
                        principalTable: "RCD_MiscConcepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_AccountBranchId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "AccountBranchId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_AccountId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_CostCenterId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_MiscConceptId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "MiscConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_Note_Ordinal",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                columns: new[] { "NoteId", "Ordinal" });

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_PersonId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_ProductPublicId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "ProductPublicId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNoteLines_ThirdPartyPersonId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "ThirdPartyPersonId");

            migrationBuilder.CreateIndex(
                name: "UK_AJU_AdjustmentNoteLines_PublicId",
                schema: "dbo",
                table: "AJU_AdjustmentNoteLines",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_ApprovedByUserId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "ApprovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_BranchId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_PreparedByUserId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "PreparedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_ReasonId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "ReasonId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_RequestedByUserId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_Status_ValueDate",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                columns: new[] { "Status", "ValueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentNotes_VoidedByUserId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "VoidedByUserId");

            migrationBuilder.CreateIndex(
                name: "UK_AJU_AdjustmentNotes_Number",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_AJU_AdjustmentNotes_PublicId",
                schema: "dbo",
                table: "AJU_AdjustmentNotes",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AJU_AdjustmentReasons_ProposedAccountId",
                schema: "dbo",
                table: "AJU_AdjustmentReasons",
                column: "ProposedAccountId");

            migrationBuilder.CreateIndex(
                name: "UK_AJU_AdjustmentReasons_Code",
                schema: "dbo",
                table: "AJU_AdjustmentReasons",
                column: "Code",
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_AJU_AdjustmentReasons_PublicId",
                schema: "dbo",
                table: "AJU_AdjustmentReasons",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AJU_AdjustmentNoteLines",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "AJU_AdjustmentNotes",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "AJU_AdjustmentReasons",
                schema: "dbo");
        }
    }
}
