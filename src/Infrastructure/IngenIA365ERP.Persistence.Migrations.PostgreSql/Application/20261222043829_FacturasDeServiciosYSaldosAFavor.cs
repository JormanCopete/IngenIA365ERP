using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class FacturasDeServiciosYSaldosAFavor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CrossDocumentNumber",
                schema: "dbo",
                table: "TES_PaymentOrders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisplayReference",
                schema: "dbo",
                table: "LND_Loans",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ObligationReference",
                schema: "dbo",
                table: "INV_DocumentPayments",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriorInvoiceLineId",
                schema: "dbo",
                table: "INV_DocumentLines",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ACC_ServiceInvoiceDefaults",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SupplierPersonId = table.Column<int>(type: "integer", nullable: false),
                    AccountId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    WithholdingConceptId = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("PK_ACC_ServiceInvoiceDefaults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceDefaults_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceDefaults_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceDefaults_COR_People_SupplierPersonId",
                        column: x => x.SupplierPersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceDefaults_COR_WithholdingConcepts_Withhold~",
                        column: x => x.WithholdingConceptId,
                        principalSchema: "dbo",
                        principalTable: "COR_WithholdingConcepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_ServiceInvoices",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SupplierPersonId = table.Column<int>(type: "integer", nullable: false),
                    Prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Cufe = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PostingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsCredit = table.Column<bool>(type: "boolean", nullable: false),
                    SupplierIsSelfWithholder = table.Column<bool>(type: "boolean", nullable: false),
                    BranchId = table.Column<int>(type: "integer", nullable: false),
                    MunicipalityDaneCode = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GroupEntryLines = table.Column<bool>(type: "boolean", nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    HeaderDiscount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    HeaderCharge = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Prepaid = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DeclaredTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RoundingDifference = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    WithholdingTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    AmountDue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAccountId = table.Column<int>(type: "integer", nullable: true),
                    ChargeAccountId = table.Column<int>(type: "integer", nullable: true),
                    PrepaidAccountId = table.Column<int>(type: "integer", nullable: true),
                    RegisteredByUserId = table.Column<int>(type: "integer", nullable: false),
                    RegisteredBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ConfirmedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VoidedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    VoidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AccountingDocumentId = table.Column<long>(type: "bigint", nullable: true),
                    PayableAccountId = table.Column<int>(type: "integer", nullable: true),
                    CorrectsInvoiceId = table.Column<int>(type: "integer", nullable: true),
                    ReplacesInvoiceId = table.Column<int>(type: "integer", nullable: true),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: true),
                    CorrectionConceptCode = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    IsReleased = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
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
                    table.PrimaryKey("PK_ACC_ServiceInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_ChartOfAccounts_ChargeAccountId",
                        column: x => x.ChargeAccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_ChartOfAccounts_DiscountAccountId",
                        column: x => x.DiscountAccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_ChartOfAccounts_PayableAccountId",
                        column: x => x.PayableAccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_ChartOfAccounts_PrepaidAccountId",
                        column: x => x.PrepaidAccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_Documents_AccountingDocumentId",
                        column: x => x.AccountingDocumentId,
                        principalSchema: "dbo",
                        principalTable: "ACC_Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_ServiceInvoices_CorrectsInvoiceId",
                        column: x => x.CorrectsInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ServiceInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_ACC_ServiceInvoices_ReplacesInvoiceId",
                        column: x => x.ReplacesInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ServiceInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_COR_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "dbo",
                        principalTable: "COR_Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoices_COR_People_SupplierPersonId",
                        column: x => x.SupplierPersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "INV_PriorSupplierInvoices",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SupplierPersonId = table.Column<int>(type: "integer", nullable: false),
                    SupplierPrefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SupplierNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Cufe = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CrossDocumentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    WithholdingTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    AmountDue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("PK_INV_PriorSupplierInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_INV_PriorSupplierInvoices_COR_People_SupplierPersonId",
                        column: x => x.SupplierPersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TES_SupplierCredits",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SupplierPersonId = table.Column<int>(type: "integer", nullable: false),
                    NotePublicId = table.Column<Guid>(type: "uuid", nullable: false),
                    NoteNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SupplierNoteNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    InvoicePublicId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CrossDocumentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    IsPriorInvoice = table.Column<bool>(type: "boolean", nullable: false),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    NoteAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    AbsorbedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OriginalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    UsedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    VoidingPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    BranchPublicId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginMessagePublicId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_TES_SupplierCredits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TES_SupplierCredits_COR_People_SupplierPersonId",
                        column: x => x.SupplierPersonId,
                        principalSchema: "dbo",
                        principalTable: "COR_People",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_ServiceInvoiceLines",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceInvoiceId = table.Column<int>(type: "integer", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DescriptionKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    Discount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    AccountId = table.Column<int>(type: "integer", nullable: true),
                    CostCenterId = table.Column<int>(type: "integer", nullable: true),
                    WithholdingConceptId = table.Column<int>(type: "integer", nullable: true),
                    ServiceDate = table.Column<DateOnly>(type: "date", nullable: true),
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
                    table.PrimaryKey("PK_ACC_ServiceInvoiceLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceLines_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceLines_ACC_ServiceInvoices_ServiceInvoiceId",
                        column: x => x.ServiceInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ServiceInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceLines_COR_CostCenters_CostCenterId",
                        column: x => x.CostCenterId,
                        principalSchema: "dbo",
                        principalTable: "COR_CostCenters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_ServiceInvoicePartySnapshots",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceInvoiceId = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    TaxId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LegalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PartyJson = table.Column<string>(type: "text", nullable: false),
                    ChangeReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("PK_ACC_ServiceInvoicePartySnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoicePartySnapshots_ACC_ServiceInvoices_Servic~",
                        column: x => x.ServiceInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ServiceInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_ServiceInvoiceRadianEvents",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceInvoiceId = table.Column<int>(type: "integer", nullable: false),
                    EventCode = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    EventDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Cude = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    RegisteredBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RegisteredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ElectronicDocumentPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("PK_ACC_ServiceInvoiceRadianEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceRadianEvents_ACC_ServiceInvoices_ServiceI~",
                        column: x => x.ServiceInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ServiceInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ACC_ServiceInvoiceTaxes",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceInvoiceId = table.Column<int>(type: "integer", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: true),
                    IsWithholding = table.Column<bool>(type: "boolean", nullable: false),
                    Kind = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    TaxDefinitionId = table.Column<int>(type: "integer", nullable: true),
                    TaxRateId = table.Column<int>(type: "integer", nullable: true),
                    TaxRateCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    DianTaxCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    WithholdingConceptId = table.Column<int>(type: "integer", nullable: true),
                    Base = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AccountId = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("PK_ACC_ServiceInvoiceTaxes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceTaxes_ACC_ChartOfAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ChartOfAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ACC_ServiceInvoiceTaxes_ACC_ServiceInvoices_ServiceInvoiceId",
                        column: x => x.ServiceInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "ACC_ServiceInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "INV_PriorSupplierInvoiceLines",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PriorSupplierInvoiceId = table.Column<int>(type: "integer", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    UnitId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    QuantityBase = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    GrossAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    VatTaxRateId = table.Column<int>(type: "integer", nullable: true),
                    VatRate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    VatAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    VatAddedToCost = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    WithholdingTaxRateId = table.Column<int>(type: "integer", nullable: true),
                    WithholdingRate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    WithholdingAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("PK_INV_PriorSupplierInvoiceLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_INV_PriorSupplierInvoiceLines_COR_TaxRates_VatTaxRateId",
                        column: x => x.VatTaxRateId,
                        principalSchema: "dbo",
                        principalTable: "COR_TaxRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_INV_PriorSupplierInvoiceLines_COR_TaxRates_WithholdingTaxRa~",
                        column: x => x.WithholdingTaxRateId,
                        principalSchema: "dbo",
                        principalTable: "COR_TaxRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_INV_PriorSupplierInvoiceLines_INV_PriorSupplierInvoices_Pri~",
                        column: x => x.PriorSupplierInvoiceId,
                        principalSchema: "dbo",
                        principalTable: "INV_PriorSupplierInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_INV_PriorSupplierInvoiceLines_INV_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "dbo",
                        principalTable: "INV_Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_INV_PriorSupplierInvoiceLines_INV_UnitsOfMeasure_UnitId",
                        column: x => x.UnitId,
                        principalSchema: "dbo",
                        principalTable: "INV_UnitsOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TES_SupplierCreditApplications",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SupplierCreditId = table.Column<int>(type: "integer", nullable: false),
                    PaymentOrderId = table.Column<int>(type: "integer", nullable: true),
                    IsAccountingPayable = table.Column<bool>(type: "boolean", nullable: false),
                    TargetCrossDocument = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TargetNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ClosedOrder = table.Column<bool>(type: "boolean", nullable: false),
                    AppliedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AppliedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ReversedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReversedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ReversalReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReversalPublicId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_TES_SupplierCreditApplications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TES_SupplierCreditApplications_TES_PaymentOrders_PaymentOrd~",
                        column: x => x.PaymentOrderId,
                        principalSchema: "dbo",
                        principalTable: "TES_PaymentOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TES_SupplierCreditApplications_TES_SupplierCredits_Supplier~",
                        column: x => x.SupplierCreditId,
                        principalSchema: "dbo",
                        principalTable: "TES_SupplierCredits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LND_Loans_DisplayReference",
                schema: "dbo",
                table: "LND_Loans",
                column: "DisplayReference",
                filter: "\"DisplayReference\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_INV_DocumentLines_PriorInvoiceLineId",
                schema: "dbo",
                table: "INV_DocumentLines",
                column: "PriorInvoiceLineId",
                filter: "\"PriorInvoiceLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceDefaults_AccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceDefaults",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceDefaults_CostCenterId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceDefaults",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceDefaults_WithholdingConceptId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceDefaults",
                column: "WithholdingConceptId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoiceDefaults_PublicId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceDefaults",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoiceDefaults_Supplier",
                schema: "dbo",
                table: "ACC_ServiceInvoiceDefaults",
                column: "SupplierPersonId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceLines_AccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceLines",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceLines_CostCenterId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceLines",
                column: "CostCenterId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceLines_DescriptionKey",
                schema: "dbo",
                table: "ACC_ServiceInvoiceLines",
                column: "DescriptionKey");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceLines_ServiceInvoiceId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceLines",
                column: "ServiceInvoiceId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoiceLines_PublicId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceLines",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoicePartySnapshots_Invoice_Version",
                schema: "dbo",
                table: "ACC_ServiceInvoicePartySnapshots",
                columns: new[] { "ServiceInvoiceId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoicePartySnapshots_PublicId",
                schema: "dbo",
                table: "ACC_ServiceInvoicePartySnapshots",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoiceRadianEvents_Invoice_Event",
                schema: "dbo",
                table: "ACC_ServiceInvoiceRadianEvents",
                columns: new[] { "ServiceInvoiceId", "EventCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoiceRadianEvents_PublicId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceRadianEvents",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_AccountingDocumentId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "AccountingDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_BranchId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_ChargeAccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "ChargeAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_CorrectsInvoiceId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "CorrectsInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_DiscountAccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "DiscountAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_PayableAccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "PayableAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_PrepaidAccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "PrepaidAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_ReplacesInvoiceId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "ReplacesInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoices_Status_IssueDate",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                columns: new[] { "Status", "IssueDate" });

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoices_Cufe",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "Cufe",
                unique: true,
                filter: "\"Cufe\" IS NOT NULL AND \"IsReleased\" = FALSE AND \"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoices_PublicId",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoices_Supplier_Kind_Number",
                schema: "dbo",
                table: "ACC_ServiceInvoices",
                columns: new[] { "SupplierPersonId", "Kind", "Prefix", "Number" },
                unique: true,
                filter: "\"Number\" IS NOT NULL AND \"IsReleased\" = FALSE AND \"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceTaxes_AccountId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceTaxes",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ACC_ServiceInvoiceTaxes_ServiceInvoiceId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceTaxes",
                column: "ServiceInvoiceId");

            migrationBuilder.CreateIndex(
                name: "UK_ACC_ServiceInvoiceTaxes_PublicId",
                schema: "dbo",
                table: "ACC_ServiceInvoiceTaxes",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_INV_PriorSupplierInvoiceLines_ProductId",
                schema: "dbo",
                table: "INV_PriorSupplierInvoiceLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_INV_PriorSupplierInvoiceLines_UnitId",
                schema: "dbo",
                table: "INV_PriorSupplierInvoiceLines",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_INV_PriorSupplierInvoiceLines_VatTaxRateId",
                schema: "dbo",
                table: "INV_PriorSupplierInvoiceLines",
                column: "VatTaxRateId");

            migrationBuilder.CreateIndex(
                name: "IX_INV_PriorSupplierInvoiceLines_WithholdingTaxRateId",
                schema: "dbo",
                table: "INV_PriorSupplierInvoiceLines",
                column: "WithholdingTaxRateId");

            migrationBuilder.CreateIndex(
                name: "UK_INV_PriorSupplierInvoiceLines_Invoice_LineNumber",
                schema: "dbo",
                table: "INV_PriorSupplierInvoiceLines",
                columns: new[] { "PriorSupplierInvoiceId", "LineNumber" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_INV_PriorSupplierInvoiceLines_PublicId",
                schema: "dbo",
                table: "INV_PriorSupplierInvoiceLines",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_INV_PriorSupplierInvoices_Cufe",
                schema: "dbo",
                table: "INV_PriorSupplierInvoices",
                column: "Cufe",
                unique: true,
                filter: "\"Cufe\" IS NOT NULL AND \"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_INV_PriorSupplierInvoices_PublicId",
                schema: "dbo",
                table: "INV_PriorSupplierInvoices",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_INV_PriorSupplierInvoices_Supplier_Number",
                schema: "dbo",
                table: "INV_PriorSupplierInvoices",
                columns: new[] { "SupplierPersonId", "SupplierPrefix", "SupplierNumber" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_TES_SupplierCreditApplications_PaymentOrderId",
                schema: "dbo",
                table: "TES_SupplierCreditApplications",
                column: "PaymentOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_TES_SupplierCreditApplications_SupplierCreditId",
                schema: "dbo",
                table: "TES_SupplierCreditApplications",
                column: "SupplierCreditId");

            migrationBuilder.CreateIndex(
                name: "UK_TES_SupplierCreditApplications_PublicId",
                schema: "dbo",
                table: "TES_SupplierCreditApplications",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TES_SupplierCredits_SupplierPersonId_Status",
                schema: "dbo",
                table: "TES_SupplierCredits",
                columns: new[] { "SupplierPersonId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UK_TES_SupplierCredits_NotePublicId",
                schema: "dbo",
                table: "TES_SupplierCredits",
                column: "NotePublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UK_TES_SupplierCredits_PublicId",
                schema: "dbo",
                table: "TES_SupplierCredits",
                column: "PublicId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_INV_DocumentLines_INV_PriorSupplierInvoiceLines_PriorInvoic~",
                schema: "dbo",
                table: "INV_DocumentLines",
                column: "PriorInvoiceLineId",
                principalSchema: "dbo",
                principalTable: "INV_PriorSupplierInvoiceLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_INV_DocumentLines_INV_PriorSupplierInvoiceLines_PriorInvoic~",
                schema: "dbo",
                table: "INV_DocumentLines");

            migrationBuilder.DropTable(
                name: "ACC_ServiceInvoiceDefaults",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_ServiceInvoiceLines",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_ServiceInvoicePartySnapshots",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_ServiceInvoiceRadianEvents",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_ServiceInvoiceTaxes",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "INV_PriorSupplierInvoiceLines",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "TES_SupplierCreditApplications",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ACC_ServiceInvoices",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "INV_PriorSupplierInvoices",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "TES_SupplierCredits",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_LND_Loans_DisplayReference",
                schema: "dbo",
                table: "LND_Loans");

            migrationBuilder.DropIndex(
                name: "IX_INV_DocumentLines_PriorInvoiceLineId",
                schema: "dbo",
                table: "INV_DocumentLines");

            migrationBuilder.DropColumn(
                name: "CrossDocumentNumber",
                schema: "dbo",
                table: "TES_PaymentOrders");

            migrationBuilder.DropColumn(
                name: "DisplayReference",
                schema: "dbo",
                table: "LND_Loans");

            migrationBuilder.DropColumn(
                name: "ObligationReference",
                schema: "dbo",
                table: "INV_DocumentPayments");

            migrationBuilder.DropColumn(
                name: "PriorInvoiceLineId",
                schema: "dbo",
                table: "INV_DocumentLines");
        }
    }
}
