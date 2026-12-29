using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryLotsAndReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "AlertStage",
                table: "ProductDocuments",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssetId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ComboServingId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeliveryId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InventoryLotId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InvoiceId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "InventoryMovements",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceiptLineId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReversesMovementId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExpiryAlertDays",
                table: "InventoryItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RemovalDays",
                table: "InventoryItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrackingMode",
                table: "InventoryItems",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "none");

            migrationBuilder.AddColumn<int>(
                name: "InventoryExpiryAlertDays",
                table: "Affiliates",
                type: "integer",
                nullable: false,
                defaultValue: 60);

            migrationBuilder.AddColumn<int>(
                name: "InventoryRemovalDays",
                table: "Affiliates",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "InventoryLots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    LotNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ExpiresAt = table.Column<DateOnly>(type: "date", nullable: true),
                    ManufacturedAt = table.Column<DateOnly>(type: "date", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    QuantityOnHand = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    AlertStage = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryLots", x => x.Id);
                    table.CheckConstraint("CK_InventoryLot_QuantityOnHand", "\"QuantityOnHand\" >= 0");
                    table.CheckConstraint("CK_InventoryLot_Status", "\"Status\" IN ('available', 'quarantine', 'recalled')");
                    table.ForeignKey(
                        name: "FK_InventoryLots_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InventoryLots_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Suppliers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Rnc = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suppliers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Suppliers_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InventoryReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    VoidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryReceipts", x => x.Id);
                    table.CheckConstraint("CK_InventoryReceipt_Status", "\"Status\" IN ('posted', 'voided')");
                    table.ForeignKey(
                        name: "FK_InventoryReceipts_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InventoryReceipts_Suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InventoryReceiptLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryLotId = table.Column<Guid>(type: "uuid", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryReceiptLines", x => x.Id);
                    table.CheckConstraint("CK_InventoryReceiptLine_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_InventoryReceiptLines_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryReceiptLines_InventoryLots_InventoryLotId",
                        column: x => x.InventoryLotId,
                        principalTable: "InventoryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryReceiptLines_InventoryReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "InventoryReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    ReceiptLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assets", x => x.Id);
                    table.CheckConstraint("CK_Asset_Status", "\"Status\" IN ('in_stock', 'allocated', 'sold', 'returned', 'retired')");
                    table.ForeignKey(
                        name: "FK_Assets_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Assets_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Assets_InventoryReceiptLines_ReceiptLineId",
                        column: x => x.ReceiptLineId,
                        principalTable: "InventoryReceiptLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Assets_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            // Movimientos anteriores: el negocio sale del producto. Solo llena nulos, así que se puede repetir sin daño.
            migrationBuilder.Sql(@"
UPDATE ""InventoryMovements"" m
SET ""AffiliateId"" = i.""AffiliateId""
FROM ""InventoryItems"" i
WHERE m.""InventoryItemId"" = i.""Id"" AND m.""AffiliateId"" IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_AffiliateId_CreatedAt",
                table: "InventoryMovements",
                columns: new[] { "AffiliateId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_AssetId",
                table: "InventoryMovements",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_ComboServingId",
                table: "InventoryMovements",
                column: "ComboServingId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_DeliveryId",
                table: "InventoryMovements",
                column: "DeliveryId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_InventoryLotId",
                table: "InventoryMovements",
                column: "InventoryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_InvoiceId",
                table: "InventoryMovements",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_OrderId",
                table: "InventoryMovements",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_ReceiptLineId",
                table: "InventoryMovements",
                column: "ReceiptLineId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_ReversesMovementId",
                table: "InventoryMovements",
                column: "ReversesMovementId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"DeliveryId\", \"ComboServingId\", \"ReceiptLineId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryItem_TrackingMode",
                table: "InventoryItems",
                sql: "\"TrackingMode\" IN ('none', 'lot', 'serial')");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_AffiliateId_Status",
                table: "Assets",
                columns: new[] { "AffiliateId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_InventoryItemId_SerialNumber",
                table: "Assets",
                columns: new[] { "InventoryItemId", "SerialNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Assets_OrderId",
                table: "Assets",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_ReceiptLineId",
                table: "Assets",
                column: "ReceiptLineId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLots_AffiliateId_ExpiresAt",
                table: "InventoryLots",
                columns: new[] { "AffiliateId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLots_InventoryItemId_LotNumber",
                table: "InventoryLots",
                columns: new[] { "InventoryItemId", "LotNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryReceiptLines_InventoryItemId",
                table: "InventoryReceiptLines",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryReceiptLines_InventoryLotId",
                table: "InventoryReceiptLines",
                column: "InventoryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryReceiptLines_ReceiptId",
                table: "InventoryReceiptLines",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryReceipts_AffiliateId_ReceivedAt",
                table: "InventoryReceipts",
                columns: new[] { "AffiliateId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryReceipts_SupplierId",
                table: "InventoryReceipts",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_AffiliateId_Name",
                table: "Suppliers",
                columns: new[] { "AffiliateId", "Name" });

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_Affiliates_AffiliateId",
                table: "InventoryMovements",
                column: "AffiliateId",
                principalTable: "Affiliates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_Assets_AssetId",
                table: "InventoryMovements",
                column: "AssetId",
                principalTable: "Assets",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_ComboServings_ComboServingId",
                table: "InventoryMovements",
                column: "ComboServingId",
                principalTable: "ComboServings",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_Deliveries_DeliveryId",
                table: "InventoryMovements",
                column: "DeliveryId",
                principalTable: "Deliveries",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_InventoryLots_InventoryLotId",
                table: "InventoryMovements",
                column: "InventoryLotId",
                principalTable: "InventoryLots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_InventoryMovements_ReversesMovementId",
                table: "InventoryMovements",
                column: "ReversesMovementId",
                principalTable: "InventoryMovements",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_InventoryReceiptLines_ReceiptLineId",
                table: "InventoryMovements",
                column: "ReceiptLineId",
                principalTable: "InventoryReceiptLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_Invoices_InvoiceId",
                table: "InventoryMovements",
                column: "InvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_Orders_OrderId",
                table: "InventoryMovements",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_Affiliates_AffiliateId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_Assets_AssetId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_ComboServings_ComboServingId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_Deliveries_DeliveryId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_InventoryLots_InventoryLotId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_InventoryMovements_ReversesMovementId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_InventoryReceiptLines_ReceiptLineId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_Invoices_InvoiceId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_Orders_OrderId",
                table: "InventoryMovements");

            migrationBuilder.DropTable(
                name: "Assets");

            migrationBuilder.DropTable(
                name: "InventoryReceiptLines");

            migrationBuilder.DropTable(
                name: "InventoryLots");

            migrationBuilder.DropTable(
                name: "InventoryReceipts");

            migrationBuilder.DropTable(
                name: "Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_AffiliateId_CreatedAt",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_AssetId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_ComboServingId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_DeliveryId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_InventoryLotId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_InvoiceId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_OrderId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_ReceiptLineId",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_ReversesMovementId",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryItem_TrackingMode",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "AlertStage",
                table: "ProductDocuments");

            migrationBuilder.DropColumn(
                name: "AffiliateId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "AssetId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "ComboServingId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "DeliveryId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "InventoryLotId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "InvoiceId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "ReceiptLineId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "ReversesMovementId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "ExpiryAlertDays",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "RemovalDays",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "TrackingMode",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "InventoryExpiryAlertDays",
                table: "Affiliates");

            migrationBuilder.DropColumn(
                name: "InventoryRemovalDays",
                table: "Affiliates");
        }
    }
}
