using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIntegrationLayer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Capabilities",
                table: "IntegrationConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "ProviderId",
                table: "IntegrationConnections",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConnectionId",
                table: "CarrierAccounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ExternalLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ExternalVersion = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    LastSyncedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    CatalogItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalLinks", x => x.Id);
                    table.CheckConstraint("CK_ExternalLink_OneSubject", "(num_nonnulls(\"OrderId\", \"CatalogItemId\", \"CustomerId\", \"PaymentId\", \"InvoiceId\") = 1 AND ((\"ExternalType\" = 'Order' AND \"OrderId\" IS NOT NULL) OR (\"ExternalType\" = 'CatalogItem' AND \"CatalogItemId\" IS NOT NULL) OR (\"ExternalType\" = 'Customer' AND \"CustomerId\" IS NOT NULL) OR (\"ExternalType\" = 'Payment' AND \"PaymentId\" IS NOT NULL) OR (\"ExternalType\" = 'Invoice' AND \"InvoiceId\" IS NOT NULL)))");
                    table.ForeignKey(
                        name: "FK_ExternalLinks_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExternalLinks_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExternalLinks_IntegrationConnections_ConnectionId",
                        column: x => x.ConnectionId,
                        principalTable: "IntegrationConnections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExternalLinks_InventoryItems_CatalogItemId",
                        column: x => x.CatalogItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExternalLinks_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExternalLinks_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExternalLinks_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntegrationEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalEventId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EventType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LockedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IntegrationEvents_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationEvents_IntegrationConnections_ConnectionId",
                        column: x => x.ConnectionId,
                        principalTable: "IntegrationConnections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntegrationJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Capability = table.Column<int>(type: "integer", nullable: false),
                    Operation = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LockedUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SubjectType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    CatalogItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationJobs", x => x.Id);
                    table.CheckConstraint("CK_IntegrationJob_Subject", "((\"SubjectType\" IS NULL AND num_nonnulls(\"OrderId\", \"CatalogItemId\", \"CustomerId\", \"PaymentId\", \"InvoiceId\") = 0) OR (num_nonnulls(\"OrderId\", \"CatalogItemId\", \"CustomerId\", \"PaymentId\", \"InvoiceId\") = 1 AND ((\"SubjectType\" = 'Order' AND \"OrderId\" IS NOT NULL) OR (\"SubjectType\" = 'CatalogItem' AND \"CatalogItemId\" IS NOT NULL) OR (\"SubjectType\" = 'Customer' AND \"CustomerId\" IS NOT NULL) OR (\"SubjectType\" = 'Payment' AND \"PaymentId\" IS NOT NULL) OR (\"SubjectType\" = 'Invoice' AND \"InvoiceId\" IS NOT NULL))))");
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_IntegrationConnections_ConnectionId",
                        column: x => x.ConnectionId,
                        principalTable: "IntegrationConnections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_InventoryItems_CatalogItemId",
                        column: x => x.CatalogItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationJobs_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntegrationProviders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Capabilities = table.Column<int>(type: "integer", nullable: false),
                    AuthKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationProviders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SyncPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncPolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SyncPolicies_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SyncPolicies_IntegrationConnections_ConnectionId",
                        column: x => x.ConnectionId,
                        principalTable: "IntegrationConnections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "IntegrationProviders",
                columns: new[] { "Id", "AuthKind", "Capabilities", "Category", "CreatedAt", "IsActive", "Key", "Name", "SortOrder", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("6f0a1c2e-0001-4c1e-9a10-000000000001"), "MerchantToken", 1, "Pos", new DateTime(2026, 12, 29, 0, 0, 0, 0, DateTimeKind.Utc), true, "clover", "Clover", 10, null },
                    { new Guid("6f0a1c2e-0002-4c1e-9a10-000000000002"), "ApiKey", 64, "Shipping", new DateTime(2026, 12, 29, 0, 0, 0, 0, DateTimeKind.Utc), true, "unitedbridge", "United Bridge", 40, null },
                    { new Guid("6f0a1c2e-0003-4c1e-9a10-000000000003"), "OAuth", 512, "Social", new DateTime(2026, 12, 29, 0, 0, 0, 0, DateTimeKind.Utc), true, "facebook", "Facebook", 70, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationConnections_AffiliateId_ProviderId",
                table: "IntegrationConnections",
                columns: new[] { "AffiliateId", "ProviderId" },
                unique: true,
                filter: "\"ProviderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationConnections_ProviderId",
                table: "IntegrationConnections",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierAccounts_ConnectionId",
                table: "CarrierAccounts",
                column: "ConnectionId",
                unique: true,
                filter: "\"ConnectionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_AffiliateId",
                table: "ExternalLinks",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_CatalogItemId",
                table: "ExternalLinks",
                column: "CatalogItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_ConnectionId_CatalogItemId",
                table: "ExternalLinks",
                columns: new[] { "ConnectionId", "CatalogItemId" },
                unique: true,
                filter: "\"CatalogItemId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_ConnectionId_CustomerId",
                table: "ExternalLinks",
                columns: new[] { "ConnectionId", "CustomerId" },
                unique: true,
                filter: "\"CustomerId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_ConnectionId_ExternalType_ExternalId",
                table: "ExternalLinks",
                columns: new[] { "ConnectionId", "ExternalType", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_ConnectionId_InvoiceId",
                table: "ExternalLinks",
                columns: new[] { "ConnectionId", "InvoiceId" },
                unique: true,
                filter: "\"InvoiceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_ConnectionId_OrderId",
                table: "ExternalLinks",
                columns: new[] { "ConnectionId", "OrderId" },
                unique: true,
                filter: "\"OrderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_ConnectionId_PaymentId",
                table: "ExternalLinks",
                columns: new[] { "ConnectionId", "PaymentId" },
                unique: true,
                filter: "\"PaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_CustomerId",
                table: "ExternalLinks",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_InvoiceId",
                table: "ExternalLinks",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_OrderId",
                table: "ExternalLinks",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLinks_PaymentId",
                table: "ExternalLinks",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationEvents_AffiliateId",
                table: "IntegrationEvents",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationEvents_ConnectionId_ExternalEventId",
                table: "IntegrationEvents",
                columns: new[] { "ConnectionId", "ExternalEventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationEvents_Status_ReceivedAt",
                table: "IntegrationEvents",
                columns: new[] { "Status", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_AffiliateId_Status",
                table: "IntegrationJobs",
                columns: new[] { "AffiliateId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_CatalogItemId",
                table: "IntegrationJobs",
                column: "CatalogItemId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_ConnectionId_IdempotencyKey",
                table: "IntegrationJobs",
                columns: new[] { "ConnectionId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_CustomerId",
                table: "IntegrationJobs",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_InvoiceId",
                table: "IntegrationJobs",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_OrderId",
                table: "IntegrationJobs",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_PaymentId",
                table: "IntegrationJobs",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationJobs_Status_NextAttemptAt",
                table: "IntegrationJobs",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationProviders_Key",
                table: "IntegrationProviders",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncPolicies_AffiliateId",
                table: "SyncPolicies",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_SyncPolicies_ConnectionId_Entity",
                table: "SyncPolicies",
                columns: new[] { "ConnectionId", "Entity" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CarrierAccounts_IntegrationConnections_ConnectionId",
                table: "CarrierAccounts",
                column: "ConnectionId",
                principalTable: "IntegrationConnections",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_IntegrationConnections_IntegrationProviders_ProviderId",
                table: "IntegrationConnections",
                column: "ProviderId",
                principalTable: "IntegrationProviders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CarrierAccounts_IntegrationConnections_ConnectionId",
                table: "CarrierAccounts");

            migrationBuilder.DropForeignKey(
                name: "FK_IntegrationConnections_IntegrationProviders_ProviderId",
                table: "IntegrationConnections");

            migrationBuilder.DropTable(
                name: "ExternalLinks");

            migrationBuilder.DropTable(
                name: "IntegrationEvents");

            migrationBuilder.DropTable(
                name: "IntegrationJobs");

            migrationBuilder.DropTable(
                name: "IntegrationProviders");

            migrationBuilder.DropTable(
                name: "SyncPolicies");

            migrationBuilder.DropIndex(
                name: "IX_IntegrationConnections_AffiliateId_ProviderId",
                table: "IntegrationConnections");

            migrationBuilder.DropIndex(
                name: "IX_IntegrationConnections_ProviderId",
                table: "IntegrationConnections");

            migrationBuilder.DropIndex(
                name: "IX_CarrierAccounts_ConnectionId",
                table: "CarrierAccounts");

            migrationBuilder.DropColumn(
                name: "Capabilities",
                table: "IntegrationConnections");

            migrationBuilder.DropColumn(
                name: "ProviderId",
                table: "IntegrationConnections");

            migrationBuilder.DropColumn(
                name: "ConnectionId",
                table: "CarrierAccounts");
        }
    }
}
