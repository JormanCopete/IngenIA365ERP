using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IngenIA365ERP.Persistence.Migrations.SqlServer.Application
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClientId = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false),
                    NoticePolicy = table.Column<short>(type: "smallint", nullable: false),
                    PaymentMeansId = table.Column<int>(type: "int", nullable: true),
                    AllowedKinds = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    CollectionPaymentMeansId = table.Column<int>(type: "int", nullable: true),
                    ResponsibleUserId = table.Column<int>(type: "int", nullable: true),
                    WebhookUrl = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    WebhookSecretProtected = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    WebhookEvents = table.Column<int>(type: "int", nullable: false),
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InboundClientId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    ExternalCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TransportServiceId = table.Column<int>(type: "int", nullable: true),
                    MiscConceptId = table.Column<int>(type: "int", nullable: true),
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
                    table.PrimaryKey("PK_COR_InboundServiceMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundServiceMappings_COR_InboundClients_InboundClientId",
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InboundClientId = table.Column<int>(type: "int", nullable: false),
                    ExternalTransactionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    StatusReasonCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    StatusReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PayloadSha256 = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CorrectionJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SalesDocumentPublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SalesDocumentNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    ServiceChargePublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReceiptPublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReceiptNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    NoticeStatus = table.Column<short>(type: "smallint", nullable: false),
                    NoticeReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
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
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TransactionId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    FromStatus = table.Column<short>(type: "smallint", nullable: true),
                    ToStatus = table.Column<short>(type: "smallint", nullable: true),
                    Outcome = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    DurationMs = table.Column<int>(type: "int", nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    DetailJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Actor = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    IsPublic = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_COR_InboundTransactionEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundTransactionEvents_COR_InboundTransactions_TransactionId",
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TransactionId = table.Column<int>(type: "int", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastHttpStatus = table.Column<int>(type: "int", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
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
                    table.PrimaryKey("PK_COR_InboundWebhookDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_COR_InboundWebhookDeliveries_COR_InboundTransactions_TransactionId",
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
                filter: "[IsDeleted] = 0");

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
                filter: "[IsDeleted] = 0");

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
                filter: "[IsDeleted] = 0");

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
