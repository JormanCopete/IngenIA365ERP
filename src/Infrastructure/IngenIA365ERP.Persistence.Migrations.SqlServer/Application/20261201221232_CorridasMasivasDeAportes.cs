using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
{
    /// <inheritdoc />
    public partial class CorridasMasivasDeAportes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LND_ContributionBulkRuns",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreditLineId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<int>(type: "int", nullable: false),
                    FiltersJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Percent = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    RepaymentChannel = table.Column<int>(type: "int", nullable: true),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    FirstDueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    OfficeId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PreviewSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PreviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TotalLines = table.Column<int>(type: "int", nullable: false),
                    IncludedCount = table.Column<int>(type: "int", nullable: false),
                    SkippedCount = table.Column<int>(type: "int", nullable: false),
                    AppliedCount = table.Column<int>(type: "int", nullable: false),
                    FailedCount = table.Column<int>(type: "int", nullable: false),
                    UndoneCount = table.Column<int>(type: "int", nullable: false),
                    PreparedByUserId = table.Column<int>(type: "int", nullable: false),
                    ConfirmedByUserId = table.Column<int>(type: "int", nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DiscardReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DiscardedByUserId = table.Column<int>(type: "int", nullable: true),
                    DiscardedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UndoReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UndoneByUserId = table.Column<int>(type: "int", nullable: true),
                    UndoneAt = table.Column<DateTime>(type: "datetime2", nullable: true),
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
                    table.PrimaryKey("PK_LND_ContributionBulkRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRuns_COR_Branches_OfficeId",
                        column: x => x.OfficeId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRuns_LND_CreditLines_CreditLineId",
                        column: x => x.CreditLineId,
                        principalSchema: "dbo",
                        principalTable: "LND_CreditLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRuns_SEC_Users_ConfirmedByUserId",
                        column: x => x.ConfirmedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRuns_SEC_Users_DiscardedByUserId",
                        column: x => x.DiscardedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRuns_SEC_Users_PreparedByUserId",
                        column: x => x.PreparedByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRuns_SEC_Users_UndoneByUserId",
                        column: x => x.UndoneByUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LND_ContributionBulkRunLines",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RunId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SourceRow = table.Column<int>(type: "int", nullable: true),
                    PersonId = table.Column<int>(type: "int", nullable: false),
                    MemberAccountId = table.Column<int>(type: "int", nullable: true),
                    AccountNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    BranchId = table.Column<int>(type: "int", nullable: true),
                    BeforeAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    BeforeChannel = table.Column<int>(type: "int", nullable: true),
                    EffectiveBefore = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    AfterAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    AfterChannel = table.Column<int>(type: "int", nullable: true),
                    EffectiveAfter = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    RequestedNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    FirstDueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    ReasonDetail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AppliedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastPeriodAtApply = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true),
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
                    table.PrimaryKey("PK_LND_ContributionBulkRunLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRunLines_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRunLines_COR_People_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRunLines_LND_ContributionBulkRuns_RunId",
                        column: x => x.RunId,
                        principalSchema: "dbo",
                        principalTable: "LND_ContributionBulkRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LND_ContributionBulkRunLines_LND_MemberAccounts_MemberAccountId",
                        column: x => x.MemberAccountId,
                        principalSchema: "dbo",
                        principalTable: "LND_MemberAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRunLines_BranchId",
                schema: "dbo",
                table: "LND_ContributionBulkRunLines",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRunLines_MemberAccountId",
                schema: "dbo",
                table: "LND_ContributionBulkRunLines",
                column: "MemberAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRunLines_PersonId",
                schema: "dbo",
                table: "LND_ContributionBulkRunLines",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRunLines_Run_Status",
                schema: "dbo",
                table: "LND_ContributionBulkRunLines",
                columns: new[] { "RunId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UK_LND_ContributionBulkRunLines_PublicId",
                schema: "dbo",
                table: "LND_ContributionBulkRunLines",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_ConfirmedByUserId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "ConfirmedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_CreditLineId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "CreditLineId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_DiscardedByUserId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "DiscardedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_Kind_Line",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                columns: new[] { "Kind", "CreditLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_OfficeId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_PreparedByUserId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "PreparedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_Status_EffectiveFrom",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                columns: new[] { "Status", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_LND_ContributionBulkRuns_UndoneByUserId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "UndoneByUserId");

            migrationBuilder.CreateIndex(
                name: "UK_LND_ContributionBulkRuns_Number",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_LND_ContributionBulkRuns_PublicId",
                schema: "dbo",
                table: "LND_ContributionBulkRuns",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LND_ContributionBulkRunLines",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "LND_ContributionBulkRuns",
                schema: "dbo");
        }
    }
}
