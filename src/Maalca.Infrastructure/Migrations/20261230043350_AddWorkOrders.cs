using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents");

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "QualityInspections",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "InventoryMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "AssetEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EquipmentPreventiveLeadDays",
                table: "Affiliates",
                type: "integer",
                nullable: false,
                defaultValue: 14);

            migrationBuilder.CreateTable(
                name: "WorkOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Status = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerSiteId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedTeamMemberId = table.Column<Guid>(type: "uuid", nullable: true),
                    DoneByTeamMemberId = table.Column<Guid>(type: "uuid", nullable: true),
                    QualityPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScheduledFor = table.Column<DateOnly>(type: "date", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DoneAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CanceledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AssetDown = table.Column<bool>(type: "boolean", nullable: false),
                    SignedByName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    SignatureUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PhotosJson = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    ResolutionNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkOrders", x => x.Id);
                    table.CheckConstraint("CK_WorkOrder_Status", "\"Status\" IN ('unassigned', 'assigned', 'in_progress', 'done', 'canceled')");
                    table.CheckConstraint("CK_WorkOrder_Type", "\"Type\" IN ('installation', 'preventive', 'corrective', 'inspection', 'removal')");
                    table.ForeignKey(
                        name: "FK_WorkOrders_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WorkOrders_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WorkOrders_CustomerSites_CustomerSiteId",
                        column: x => x.CustomerSiteId,
                        principalTable: "CustomerSites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WorkOrders_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WorkOrders_QualityPlans_QualityPlanId",
                        column: x => x.QualityPlanId,
                        principalTable: "QualityPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WorkOrders_TeamMembers_AssignedTeamMemberId",
                        column: x => x.AssignedTeamMemberId,
                        principalTable: "TeamMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WorkOrders_TeamMembers_DoneByTeamMemberId",
                        column: x => x.DoneByTeamMemberId,
                        principalTable: "TeamMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "WorkOrderParts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryLotId = table.Column<Guid>(type: "uuid", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkOrderParts", x => x.Id);
                    table.CheckConstraint("CK_WorkOrderPart_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_WorkOrderParts_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrderParts_InventoryLots_InventoryLotId",
                        column: x => x.InventoryLotId,
                        principalTable: "InventoryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WorkOrderParts_WorkOrders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_WorkOrderId",
                table: "QualityInspections",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_WorkOrderId",
                table: "InventoryMovements",
                column: "WorkOrderId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"DeliveryId\", \"ComboServingId\", \"ReceiptLineId\", \"WorkOrderId\") <= 1");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEvents_WorkOrderId",
                table: "AssetEvents",
                column: "WorkOrderId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"WorkOrderId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents",
                sql: "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note', 'serviced')");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderParts_InventoryItemId",
                table: "WorkOrderParts",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderParts_InventoryLotId",
                table: "WorkOrderParts",
                column: "InventoryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderParts_WorkOrderId",
                table: "WorkOrderParts",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_AffiliateId_Status",
                table: "WorkOrders",
                columns: new[] { "AffiliateId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_AssignedTeamMemberId_Status",
                table: "WorkOrders",
                columns: new[] { "AssignedTeamMemberId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_CustomerId",
                table: "WorkOrders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_CustomerSiteId",
                table: "WorkOrders",
                column: "CustomerSiteId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_DoneByTeamMemberId",
                table: "WorkOrders",
                column: "DoneByTeamMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_OneOpenPerAsset",
                table: "WorkOrders",
                columns: new[] { "AssetId", "Type" },
                unique: true,
                filter: "\"Type\" IN ('installation', 'preventive') AND \"Status\" IN ('unassigned', 'assigned', 'in_progress')");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrders_QualityPlanId",
                table: "WorkOrders",
                column: "QualityPlanId");

            migrationBuilder.AddForeignKey(
                name: "FK_AssetEvents_WorkOrders_WorkOrderId",
                table: "AssetEvents",
                column: "WorkOrderId",
                principalTable: "WorkOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryMovements_WorkOrders_WorkOrderId",
                table: "InventoryMovements",
                column: "WorkOrderId",
                principalTable: "WorkOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_QualityInspections_WorkOrders_WorkOrderId",
                table: "QualityInspections",
                column: "WorkOrderId",
                principalTable: "WorkOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssetEvents_WorkOrders_WorkOrderId",
                table: "AssetEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryMovements_WorkOrders_WorkOrderId",
                table: "InventoryMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_QualityInspections_WorkOrders_WorkOrderId",
                table: "QualityInspections");

            migrationBuilder.DropTable(
                name: "WorkOrderParts");

            migrationBuilder.DropTable(
                name: "WorkOrders");

            migrationBuilder.DropIndex(
                name: "IX_QualityInspections_WorkOrderId",
                table: "QualityInspections");

            migrationBuilder.DropIndex(
                name: "IX_InventoryMovements_WorkOrderId",
                table: "InventoryMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements");

            migrationBuilder.DropIndex(
                name: "IX_AssetEvents_WorkOrderId",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "QualityInspections");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "InventoryMovements");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "AssetEvents");

            migrationBuilder.DropColumn(
                name: "EquipmentPreventiveLeadDays",
                table: "Affiliates");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryMovement_OneSource",
                table: "InventoryMovements",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\", \"DeliveryId\", \"ComboServingId\", \"ReceiptLineId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_OneSource",
                table: "AssetEvents",
                sql: "num_nonnulls(\"OrderId\", \"InvoiceId\") <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssetEvent_Type",
                table: "AssetEvents",
                sql: "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note')");
        }
    }
}
