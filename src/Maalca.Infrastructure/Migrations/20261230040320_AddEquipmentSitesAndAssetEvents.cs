using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipmentSitesAndAssetEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RequiresInstallation",
                table: "InventoryItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "WarrantyMonths",
                table: "InventoryItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerId",
                table: "Assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerSiteId",
                table: "Assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HealthOverride",
                table: "Assets",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "InstalledAt",
                table: "Assets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InvoiceId",
                table: "Assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationNote",
                table: "Assets",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Ownership",
                table: "Assets",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "own");

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleTeamMemberId",
                table: "Assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "WarrantyUntil",
                table: "Assets",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerSites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    GpsLat = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    GpsLng = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    ContactName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ContactPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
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
                    table.PrimaryKey("PK_CustomerSites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerSites_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerSites_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssetEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerSiteId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetEvents", x => x.Id);
                    table.CheckConstraint("CK_AssetEvent_OneSource", "num_nonnulls(\"OrderId\", \"InvoiceId\") <= 1");
                    table.CheckConstraint("CK_AssetEvent_Type", "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note')");
                    table.ForeignKey(
                        name: "FK_AssetEvents_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssetEvents_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssetEvents_CustomerSites_CustomerSiteId",
                        column: x => x.CustomerSiteId,
                        principalTable: "CustomerSites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AssetEvents_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AssetEvents_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AssetEvents_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_AffiliateId_CustomerId",
                table: "Assets",
                columns: new[] { "AffiliateId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_CustomerId",
                table: "Assets",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_CustomerSiteId",
                table: "Assets",
                column: "CustomerSiteId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_InvoiceId",
                table: "Assets",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_ResponsibleTeamMemberId",
                table: "Assets",
                column: "ResponsibleTeamMemberId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_HealthOverride",
                table: "Assets",
                sql: "\"HealthOverride\" IS NULL OR \"HealthOverride\" IN ('out_of_service')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_Ownership",
                table: "Assets",
                sql: "\"Ownership\" IN ('own', 'customer', 'rented')");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_AffiliateId",
                table: "AssetEvents",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_AssetId_OccurredAt",
                table: "AssetEvents",
                columns: new[] { "AssetId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_CustomerId",
                table: "AssetEvents",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_CustomerSiteId",
                table: "AssetEvents",
                column: "CustomerSiteId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_InvoiceId",
                table: "AssetEvents",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_OrderId",
                table: "AssetEvents",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSites_AffiliateId",
                table: "CustomerSites",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSites_CustomerId_Name",
                table: "CustomerSites",
                columns: new[] { "CustomerId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_CustomerSites_CustomerSiteId",
                table: "Assets",
                column: "CustomerSiteId",
                principalTable: "CustomerSites",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_Customers_CustomerId",
                table: "Assets",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_Invoices_InvoiceId",
                table: "Assets",
                column: "InvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_TeamMembers_ResponsibleTeamMemberId",
                table: "Assets",
                column: "ResponsibleTeamMemberId",
                principalTable: "TeamMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_CustomerSites_CustomerSiteId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_Assets_Customers_CustomerId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_Assets_Invoices_InvoiceId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_Assets_TeamMembers_ResponsibleTeamMemberId",
                table: "Assets");

            migrationBuilder.DropTable(
                name: "AssetEvents");

            migrationBuilder.DropTable(
                name: "CustomerSites");

            migrationBuilder.DropIndex(
                name: "IX_Assets_AffiliateId_CustomerId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_CustomerId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_CustomerSiteId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_InvoiceId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_ResponsibleTeamMemberId",
                table: "Assets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_HealthOverride",
                table: "Assets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_Ownership",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "RequiresInstallation",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "WarrantyMonths",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "CustomerSiteId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "HealthOverride",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "InstalledAt",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "InvoiceId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "LocationNote",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "Ownership",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "ResponsibleTeamMemberId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "WarrantyUntil",
                table: "Assets");
        }
    }
}
