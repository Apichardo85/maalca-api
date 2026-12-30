using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetRentals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkOrder_Type",
                table: "WorkOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_Status",
                table: "Assets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents");

            migrationBuilder.AddColumn<Guid>(
                name: "AssetRentalId",
                table: "WorkOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssetRentalId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssetRentalId",
                table: "AssetEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AssetRentals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerSiteId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    PlannedEndOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Cycle = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Deposit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DepositReturned = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetRentals", x => x.Id);
                    table.CheckConstraint("CK_AssetRental_Amounts", "\"Rate\" > 0 AND \"Deposit\" >= 0 AND (\"DepositReturned\" IS NULL OR \"DepositReturned\" >= 0)");
                    table.CheckConstraint("CK_AssetRental_Cycle", "\"Cycle\" IN ('weekly', 'monthly')");
                    table.CheckConstraint("CK_AssetRental_Status", "\"Status\" IN ('active', 'ended', 'canceled')");
                    table.ForeignKey(
                        name: "FK_AssetRentals_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssetRentals_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssetRentals_CustomerSites_CustomerSiteId",
                        column: x => x.CustomerSiteId,
                        principalTable: "CustomerSites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AssetRentals_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssetRentalCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetRentalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Prorated = table.Column<bool>(type: "boolean", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetRentalCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetRentalCharges_AssetRentals_AssetRentalId",
                        column: x => x.AssetRentalId,
                        principalTable: "AssetRentals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssetRentalCharges_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_AssetRentalId",
                table: "WorkOrders",
                column: "AssetRentalId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkOrder_Type",
                table: "WorkOrders",
                sql: "\"Type\" IN ('installation', 'preventive', 'corrective', 'inspection', 'removal', 'delivery')");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_AssetRentalId",
                table: "InventoryMovements",
                column: "AssetRentalId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"DeliveryId\", \"ComboServingId\", \"ReceiptLineId\", \"WorkOrderId\", \"AssetRentalId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_Status",
                table: "Assets",
                sql: "\"Status\" IN ('in_stock', 'allocated', 'sold', 'rented', 'returned', 'retired')");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_AssetRentalId",
                table: "AssetEvents",
                column: "AssetRentalId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"WorkOrderId\", \"AssetRentalId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents",
                sql: "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note', 'serviced', 'rented')");

            migrationBuilder.CreateIndex(
                name: "IX_AssetRentalCharges_AssetRentalId_PeriodStart",
                table: "AssetRentalCharges",
                columns: new[] { "AssetRentalId", "PeriodStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssetRentalCharges_InvoiceId",
                table: "AssetRentalCharges",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetRentals_AffiliateId_Status",
                table: "AssetRentals",
                columns: new[] { "AffiliateId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetRentals_CustomerId",
                table: "AssetRentals",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetRentals_CustomerSiteId",
                table: "AssetRentals",
                column: "CustomerSiteId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetRentals_OneActivePerAsset",
                table: "AssetRentals",
                column: "AssetId",
                unique: true,
                filter: "\"Status\" = 'active'");

            migrationBuilder.AddForeignKey(
                name: "FK_AssetEvents_AssetRentals_AssetRentalId",
                table: "AssetEvents",
                column: "AssetRentalId",
                principalTable: "AssetRentals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_AssetRentals_AssetRentalId",
                table: "InventoryMovements",
                column: "AssetRentalId",
                principalTable: "AssetRentals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkOrders_AssetRentals_AssetRentalId",
                table: "WorkOrders",
                column: "AssetRentalId",
                principalTable: "AssetRentals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssetEvents_AssetRentals_AssetRentalId",
                table: "AssetEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_AssetRentals_AssetRentalId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkOrders_AssetRentals_AssetRentalId",
                table: "WorkOrders");

            migrationBuilder.DropTable(
                name: "AssetRentalCharges");

            migrationBuilder.DropTable(
                name: "AssetRentals");

            migrationBuilder.DropIndex(
                name: "IX_WorkOrders_AssetRentalId",
                table: "WorkOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkOrder_Type",
                table: "WorkOrders");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_AssetRentalId",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_Status",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_AssetEvents_AssetRentalId",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents");

            migrationBuilder.DropColumn(
                name: "AssetRentalId",
                table: "WorkOrders");

            migrationBuilder.DropColumn(
                name: "AssetRentalId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "AssetRentalId",
                table: "AssetEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkOrder_Type",
                table: "WorkOrders",
                sql: "\"Type\" IN ('installation', 'preventive', 'corrective', 'inspection', 'removal')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"DeliveryId\", \"ComboServingId\", \"ReceiptLineId\", \"WorkOrderId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_Status",
                table: "Assets",
                sql: "\"Status\" IN ('in_stock', 'allocated', 'sold', 'returned', 'retired')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"WorkOrderId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents",
                sql: "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note', 'serviced')");
        }
    }
}
