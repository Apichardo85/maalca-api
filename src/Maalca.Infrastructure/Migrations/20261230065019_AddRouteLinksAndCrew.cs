using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRouteLinksAndCrew : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RouteStop_KindSubject",
                table: "RouteStops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents");

            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                table: "RouteStops",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "RouteStops",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssetId",
                table: "DeliveryItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotosJson",
                table: "Deliveries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignatureUrl",
                table: "Deliveries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignedByName",
                table: "Deliveries",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeliveryId",
                table: "AssetEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RouteCrewMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    RouteId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamMemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RouteCrewMembers", x => x.Id);
                    table.CheckConstraint("CK_RouteCrewMember_Role", "\"Role\" IN ('driver', 'technician', 'helper')");
                    table.ForeignKey(
                        name: "FK_RouteCrewMembers_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RouteCrewMembers_DeliveryRoutes_RouteId",
                        column: x => x.RouteId,
                        principalTable: "DeliveryRoutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RouteCrewMembers_TeamMembers_TeamMemberId",
                        column: x => x.TeamMemberId,
                        principalTable: "TeamMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_DriverId",
                table: "Vehicles",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_RouteTemplates_DriverId",
                table: "RouteTemplates",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_RouteStops_OrderId_Pending",
                table: "RouteStops",
                column: "OrderId",
                unique: true,
                filter: "\"OrderId\" IS NOT NULL AND \"Status\" = 'pending'");

            migrationBuilder.CreateIndex(
                name: "IX_RouteStops_WorkOrderId_Pending",
                table: "RouteStops",
                column: "WorkOrderId",
                unique: true,
                filter: "\"WorkOrderId\" IS NOT NULL AND \"Status\" = 'pending'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RouteStop_KindSubject",
                table: "RouteStops",
                sql: "(\"Kind\" = 'delivery' AND \"CustomerId\" IS NOT NULL AND \"PickupRequestId\" IS NULL AND \"WorkOrderId\" IS NULL) OR (\"Kind\" = 'pickup' AND \"PickupRequestId\" IS NOT NULL AND \"CustomerId\" IS NULL AND \"OrderId\" IS NULL AND \"WorkOrderId\" IS NULL) OR (\"Kind\" = 'service' AND \"WorkOrderId\" IS NOT NULL AND \"CustomerId\" IS NOT NULL AND \"PickupRequestId\" IS NULL AND \"OrderId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryRoutes_DriverId",
                table: "DeliveryRoutes",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryItems_AssetId",
                table: "DeliveryItems",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_DeliveryId",
                table: "AssetEvents",
                column: "DeliveryId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"WorkOrderId\", \"AssetRentalId\", \"DeliveryId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents",
                sql: "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note', 'serviced', 'rented', 'delivered')");

            migrationBuilder.CreateIndex(
                name: "IX_RouteCrewMembers_AffiliateId_TeamMemberId",
                table: "RouteCrewMembers",
                columns: new[] { "AffiliateId", "TeamMemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_RouteCrewMembers_RouteId_TeamMemberId",
                table: "RouteCrewMembers",
                columns: new[] { "RouteId", "TeamMemberId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RouteCrewMembers_TeamMemberId",
                table: "RouteCrewMembers",
                column: "TeamMemberId");

            migrationBuilder.AddForeignKey(
                name: "FK_AssetEvents_Deliveries_DeliveryId",
                table: "AssetEvents",
                column: "DeliveryId",
                principalTable: "Deliveries",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryItems_Assets_AssetId",
                table: "DeliveryItems",
                column: "AssetId",
                principalTable: "Assets",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryRoutes_TeamMembers_DriverId",
                table: "DeliveryRoutes",
                column: "DriverId",
                principalTable: "TeamMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteStops_Orders_OrderId",
                table: "RouteStops",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteStops_WorkOrders_WorkOrderId",
                table: "RouteStops",
                column: "WorkOrderId",
                principalTable: "WorkOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteTemplates_TeamMembers_DriverId",
                table: "RouteTemplates",
                column: "DriverId",
                principalTable: "TeamMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Vehicles_TeamMembers_DriverId",
                table: "Vehicles",
                column: "DriverId",
                principalTable: "TeamMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssetEvents_Deliveries_DeliveryId",
                table: "AssetEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryItems_Assets_AssetId",
                table: "DeliveryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryRoutes_TeamMembers_DriverId",
                table: "DeliveryRoutes");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteStops_Orders_OrderId",
                table: "RouteStops");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteStops_WorkOrders_WorkOrderId",
                table: "RouteStops");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteTemplates_TeamMembers_DriverId",
                table: "RouteTemplates");

            migrationBuilder.DropForeignKey(
                name: "FK_Vehicles_TeamMembers_DriverId",
                table: "Vehicles");

            migrationBuilder.DropTable(
                name: "RouteCrewMembers");

            migrationBuilder.DropIndex(
                name: "IX_Vehicles_DriverId",
                table: "Vehicles");

            migrationBuilder.DropIndex(
                name: "IX_RouteTemplates_DriverId",
                table: "RouteTemplates");

            migrationBuilder.DropIndex(
                name: "IX_RouteStops_OrderId_Pending",
                table: "RouteStops");

            migrationBuilder.DropIndex(
                name: "IX_RouteStops_WorkOrderId_Pending",
                table: "RouteStops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RouteStop_KindSubject",
                table: "RouteStops");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryRoutes_DriverId",
                table: "DeliveryRoutes");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryItems_AssetId",
                table: "DeliveryItems");

            migrationBuilder.DropIndex(
                name: "IX_AssetEvents_DeliveryId",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "AssetId",
                table: "DeliveryItems");

            migrationBuilder.DropColumn(
                name: "PhotosJson",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "SignatureUrl",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "SignedByName",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "DeliveryId",
                table: "AssetEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RouteStop_KindSubject",
                table: "RouteStops",
                sql: "(\"Kind\" = 'delivery' AND \"CustomerId\" IS NOT NULL AND \"PickupRequestId\" IS NULL) OR (\"Kind\" = 'pickup' AND \"PickupRequestId\" IS NOT NULL AND \"CustomerId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"WorkOrderId\", \"AssetRentalId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents",
                sql: "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note', 'serviced', 'rented')");
        }
    }
}
