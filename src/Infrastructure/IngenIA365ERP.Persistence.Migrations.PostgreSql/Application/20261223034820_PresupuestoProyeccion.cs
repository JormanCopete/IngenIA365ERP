using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class PresupuestoProyeccion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReturnReason",
                schema: "dbo",
                table: "ACC_Budgets",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAt",
                schema: "dbo",
                table: "ACC_Budgets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmittedBy",
                schema: "dbo",
                table: "ACC_Budgets",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScenarioLineId",
                schema: "dbo",
                table: "ACC_BudgetLines",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ACC_BudgetHistory",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<byte>(type: "smallint", nullable: true),
                    AccountId = table.Column<int>(type: "integer", nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FileName = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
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
                    table.PrimaryKey("PK_ACC_BudgetHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetHistory_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetHistory_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetHistory_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_BudgetNotes",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<byte>(type: "smallint", nullable: false),
                    AccountId = table.Column<int>(type: "integer", nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    Text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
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
                    table.PrimaryKey("PK_ACC_BudgetNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetNotes_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetNotes_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetNotes_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_BudgetOwners",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    AccountPrefix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("PK_ACC_BudgetOwners", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetOwners_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetOwners_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_BudgetScenarios",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Detail = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    HistoryFromYear = table.Column<int>(type: "integer", nullable: false),
                    HistoryUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    ExcludedMonths = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ExcludedVouchers = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    RoundTo = table.Column<int>(type: "integer", nullable: false),
                    CalculatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConvertedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConvertedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_ACC_BudgetScenarios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ACC_ReportViews",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReportKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    OwnerEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    IsShared = table.Column<bool>(type: "boolean", nullable: false),
                    Settings = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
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
                    table.PrimaryKey("PK_ACC_ReportViews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ACC_BudgetAssumptions",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ScenarioId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BaseValue = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    Value = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    IsEstimated = table.Column<bool>(type: "boolean", nullable: false),
                    Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("PK_ACC_BudgetAssumptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetAssumptions_ACC_BudgetScenarios_ScenarioId",
                        column: x => x.ScenarioId,
                        principalSchema: "dbo",
                        principalTable: "ACC_BudgetScenarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ACC_BudgetRules",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ScenarioId = table.Column<int>(type: "integer", nullable: true),
                    AccountPrefix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Factor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExtraPercent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    FromMonth = table.Column<byte>(type: "smallint", nullable: false),
                    Spread = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    SpreadPercents = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    FixedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    LastMonths = table.Column<byte>(type: "smallint", nullable: true),
                    YearWeights = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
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
                    table.PrimaryKey("PK_ACC_BudgetRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetRules_ACC_BudgetScenarios_ScenarioId",
                        column: x => x.ScenarioId,
                        principalSchema: "dbo",
                        principalTable: "ACC_BudgetScenarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetRules_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetRules_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_BudgetScenarioLines",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ScenarioId = table.Column<int>(type: "integer", nullable: false),
                    AccountId = table.Column<int>(type: "integer", nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    Calculated = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Manual = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    BaseAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NeedsReview = table.Column<bool>(type: "boolean", nullable: false),
                    Explanation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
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
                    table.PrimaryKey("PK_ACC_BudgetScenarioLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetScenarioLines_ACC_BudgetScenarios_ScenarioId",
                        column: x => x.ScenarioId,
                        principalSchema: "dbo",
                        principalTable: "ACC_BudgetScenarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetScenarioLines_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetScenarioLines_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_BudgetScenarioLines_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetLines_ScenarioLineId",
                schema: "dbo",
                table: "ACC_BudgetLines",
                column: "ScenarioLineId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetAssumptions_Kind",
                schema: "dbo",
                table: "ACC_BudgetAssumptions",
                columns: new[] { "ScenarioId", "Kind" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetAssumptions_PublicId",
                schema: "dbo",
                table: "ACC_BudgetAssumptions",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetHistory_AccountId",
                schema: "dbo",
                table: "ACC_BudgetHistory",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetHistory_BranchId",
                schema: "dbo",
                table: "ACC_BudgetHistory",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetHistory_CostCenterId",
                schema: "dbo",
                table: "ACC_BudgetHistory",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetHistory_Key",
                schema: "dbo",
                table: "ACC_BudgetHistory",
                columns: new[] { "Year", "AccountId", "BranchId", "CostCenterId", "Month" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetHistory_PublicId",
                schema: "dbo",
                table: "ACC_BudgetHistory",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetNotes_AccountId",
                schema: "dbo",
                table: "ACC_BudgetNotes",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetNotes_BranchId",
                schema: "dbo",
                table: "ACC_BudgetNotes",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetNotes_CostCenterId",
                schema: "dbo",
                table: "ACC_BudgetNotes",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetNotes_Period_Account",
                schema: "dbo",
                table: "ACC_BudgetNotes",
                columns: new[] { "Year", "Month", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetNotes_PublicId",
                schema: "dbo",
                table: "ACC_BudgetNotes",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetOwners_BranchId",
                schema: "dbo",
                table: "ACC_BudgetOwners",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetOwners_CostCenterId",
                schema: "dbo",
                table: "ACC_BudgetOwners",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetOwners_PublicId",
                schema: "dbo",
                table: "ACC_BudgetOwners",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetRules_BranchId",
                schema: "dbo",
                table: "ACC_BudgetRules",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetRules_CostCenterId",
                schema: "dbo",
                table: "ACC_BudgetRules",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetRules_ScenarioId",
                schema: "dbo",
                table: "ACC_BudgetRules",
                column: "ScenarioId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetRules_PublicId",
                schema: "dbo",
                table: "ACC_BudgetRules",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetScenarioLines_AccountId",
                schema: "dbo",
                table: "ACC_BudgetScenarioLines",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetScenarioLines_BranchId",
                schema: "dbo",
                table: "ACC_BudgetScenarioLines",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_BudgetScenarioLines_CostCenterId",
                schema: "dbo",
                table: "ACC_BudgetScenarioLines",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetScenarioLines_Key",
                schema: "dbo",
                table: "ACC_BudgetScenarioLines",
                columns: new[] { "ScenarioId", "AccountId", "BranchId", "CostCenterId" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetScenarioLines_PublicId",
                schema: "dbo",
                table: "ACC_BudgetScenarioLines",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetScenarios_PublicId",
                schema: "dbo",
                table: "ACC_BudgetScenarios",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_BudgetScenarios_Year_Name",
                schema: "dbo",
                table: "ACC_BudgetScenarios",
                columns: new[] { "Year", "Name" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ReportViews_Owner_Name",
                schema: "dbo",
                table: "ACC_ReportViews",
                columns: new[] { "ReportKey", "OwnerEmail", "Name" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ReportViews_PublicId",
                schema: "dbo",
                table: "ACC_ReportViews",
                column: "PublicId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ACC_BudgetLines_ACC_BudgetScenarioLines_ScenarioLineId",
                schema: "dbo",
                table: "ACC_BudgetLines",
                column: "ScenarioLineId",
                principalSchema: "dbo",
                principalTable: "ACC_BudgetScenarioLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ACC_BudgetLines_ACC_BudgetScenarioLines_ScenarioLineId",
                schema: "dbo",
                table: "ACC_BudgetLines");

            migrationBuilder.DropTable(
                name: "ACC_BudgetAssumptions",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_BudgetHistory",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_BudgetNotes",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_BudgetOwners",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_BudgetRules",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_BudgetScenarioLines",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_ReportViews",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_BudgetScenarios",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_ACC_BudgetLines_ScenarioLineId",
                schema: "dbo",
                table: "ACC_BudgetLines");

            migrationBuilder.DropColumn(
                name: "ReturnReason",
                schema: "dbo",
                table: "ACC_Budgets");

            migrationBuilder.DropColumn(
                name: "SubmittedAt",
                schema: "dbo",
                table: "ACC_Budgets");

            migrationBuilder.DropColumn(
                name: "SubmittedBy",
                schema: "dbo",
                table: "ACC_Budgets");

            migrationBuilder.DropColumn(
                name: "ScenarioLineId",
                schema: "dbo",
                table: "ACC_BudgetLines");
        }
    }
}
