using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.PostgreSql.Application
{
    /// <inheritdoc />
    public partial class IntegracionesDeEntrada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "COR_InboundClients",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClientId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false),
                    NoticePolicy = table.Column<short>(type: "smallint", nullable: false),
                    PaymentMeansId = table.Column<int>(type: "integer", nullable: true),
                    AllowedKinds = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    CollectionPaymentMeansId = table.Column<int>(type: "integer", nullable: true),
                    ResponsibleUserId = table.Column<int>(type: "integer", nullable: true),
                    WebhookUrl = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    WebhookSecretProtected = table.Column<string>(type: "text", nullable: true),
                    WebhookEvents = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_COR_InboundClients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundClients_SEC_Users_ResponsibleUserId",
                        column: x => x.ResponsibleUserId,
                        principalSchema: "dbo",
                        principalTable: "SEC_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "COR_InboundServiceMappings",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InboundClientId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    ExternalCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TransportServiceId = table.Column<int>(type: "integer", nullable: true),
                    MiscConceptId = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("PK_COR_InboundServiceMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundServiceMappings_COR_InboundClients_InboundClient~",
                        column: x => x.InboundClientId,
                        principalSchema: "dbo",
                        principalTable: "COR_InboundClients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_COR_InboundServiceMappings_RCD_MiscConcepts_MiscConceptId",
                        column: x => x.MiscConceptId,
                        principalSchema: "dbo",
                        principalTable: "RCD_MiscConcepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_COR_InboundServiceMappings_TRN_Services_TransportServiceId",
                        column: x => x.TransportServiceId,
                        principalSchema: "dbo",
                        principalTable: "TRN_Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "COR_InboundTransactions",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InboundClientId = table.Column<int>(type: "integer", nullable: false),
                    ExternalTransactionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    StatusReasonCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    PayloadSha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CorrectionJson = table.Column<string>(type: "text", nullable: true),
                    SalesDocumentPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    SalesDocumentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ServiceChargePublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceiptPublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    NoticeStatus = table.Column<short>(type: "smallint", nullable: false),
                    NoticeReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("PK_COR_InboundTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundTransactions_COR_InboundClients_InboundClientId",
                        column: x => x.InboundClientId,
                        principalSchema: "dbo",
                        principalTable: "COR_InboundClients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "COR_InboundTransactionEvents",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TransactionId = table.Column<int>(type: "integer", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    FromStatus = table.Column<short>(type: "smallint", nullable: true),
                    ToStatus = table.Column<short>(type: "smallint", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    DurationMs = table.Column<int>(type: "integer", nullable: true),
                    ErrorCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    DetailJson = table.Column<string>(type: "text", nullable: true),
                    Actor = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    IsPublic = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_COR_InboundTransactionEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundTransactionEvents_COR_InboundTransactions_Transa~",
                        column: x => x.TransactionId,
                        principalSchema: "dbo",
                        principalTable: "COR_InboundTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "COR_InboundWebhookDeliveries",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TransactionId = table.Column<int>(type: "integer", nullable: false),
                    EventType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastHttpStatus = table.Column<int>(type: "integer", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("PK_COR_InboundWebhookDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundWebhookDeliveries_COR_InboundTransactions_Transa~",
                        column: x => x.TransactionId,
                        principalSchema: "dbo",
                        principalTable: "COR_InboundTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundClients_ResponsibleUserId",
                schema: "dbo",
                table: "COR_InboundClients",
                column: "ResponsibleUserId");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundClients_ClientId",
                schema: "dbo",
                table: "COR_InboundClients",
                column: "ClientId",
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundClients_PublicId",
                schema: "dbo",
                table: "COR_InboundClients",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundServiceMappings_MiscConceptId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                column: "MiscConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundServiceMappings_TransportServiceId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                column: "TransportServiceId");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundServiceMappings_Client_Kind_Code",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                columns: new[] { "InboundClientId", "Kind", "ExternalCode" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundServiceMappings_PublicId",
                schema: "dbo",
                table: "COR_InboundServiceMappings",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundTransactionEvents_Transaction",
                schema: "dbo",
                table: "COR_InboundTransactionEvents",
                columns: new[] { "TransactionId", "Id" });

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundTransactionEvents_PublicId",
                schema: "dbo",
                table: "COR_InboundTransactionEvents",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundTransactions_ReceivedAt",
                schema: "dbo",
                table: "COR_InboundTransactions",
                column: "ReceivedAt");

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundTransactions_Status_Next",
                schema: "dbo",
                table: "COR_InboundTransactions",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundTransactions_Client_External",
                schema: "dbo",
                table: "COR_InboundTransactions",
                columns: new[] { "InboundClientId", "ExternalTransactionId" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundTransactions_PublicId",
                schema: "dbo",
                table: "COR_InboundTransactions",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundWebhookDeliveries_Status_Next",
                schema: "dbo",
                table: "COR_InboundWebhookDeliveries",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_COR_InboundWebhookDeliveries_TransactionId",
                schema: "dbo",
                table: "COR_InboundWebhookDeliveries",
                column: "TransactionId");

            migrationBuilder.CreateIndex(
                name: "UK_COR_InboundWebhookDeliveries_PublicId",
                schema: "dbo",
                table: "COR_InboundWebhookDeliveries",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "COR_InboundServiceMappings",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "COR_InboundTransactionEvents",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "COR_InboundWebhookDeliveries",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "COR_InboundTransactions",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "COR_InboundClients",
                schema: "dbo");
        }
    }
}
