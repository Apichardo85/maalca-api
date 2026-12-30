using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddQualityEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DefaultQualityPlanId",
                table: "InventoryItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "QualityPlanId",
                table: "Assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "QualityPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IntervalDays = table.Column<int>(type: "integer", nullable: true),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsPublic = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    IsDemo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualityPlans", x => x.Id);
                    table.CheckConstraint("CK_QualityPlan_Interval", "\"IntervalDays\" IS NULL OR \"IntervalDays\" BETWEEN 1 AND 3650");
                    table.ForeignKey(
                        name: "FK_QualityPlans_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_QualityPlans_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "QualityInspections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    QualityPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    InspectedAt = table.Column<DateOnly>(type: "date", nullable: false),
                    Result = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    CertificateUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsPublic = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: true),
                    InventoryLotId = table.Column<Guid>(type: "uuid", nullable: true),
                    DoneByTeamMemberId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualityInspections", x => x.Id);
                    table.CheckConstraint("CK_QualityInspection_OneSubject", "num_nonnulls(\"AssetId\", \"VehicleId\", \"InventoryLotId\") <= 1");
                    table.CheckConstraint("CK_QualityInspection_Result", "\"Result\" IN ('pass', 'fail', 'observations')");
                    table.ForeignKey(
                        name: "FK_QualityInspections_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_QualityInspections_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_QualityInspections_InventoryLots_InventoryLotId",
                        column: x => x.InventoryLotId,
                        principalTable: "InventoryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_QualityInspections_QualityPlans_QualityPlanId",
                        column: x => x.QualityPlanId,
                        principalTable: "QualityPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_QualityInspections_TeamMembers_DoneByTeamMemberId",
                        column: x => x.DoneByTeamMemberId,
                        principalTable: "TeamMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_QualityInspections_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "QualityParameters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QualityPlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "number"),
                    Min = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    Max = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    IsRequired = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualityParameters", x => x.Id);
                    table.CheckConstraint("CK_QualityParameter_Kind", "\"Kind\" IN ('number', 'check')");
                    table.ForeignKey(
                        name: "FK_QualityParameters_QualityPlans_QualityPlanId",
                        column: x => x.QualityPlanId,
                        principalTable: "QualityPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "QualityReadings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QualityInspectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    QualityParameterId = table.Column<Guid>(type: "uuid", nullable: false),
                    NumericValue = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    CheckValue = table.Column<bool>(type: "boolean", nullable: true),
                    Conforms = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualityReadings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QualityReadings_QualityInspections_QualityInspectionId",
                        column: x => x.QualityInspectionId,
                        principalTable: "QualityInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_QualityReadings_QualityParameters_QualityParameterId",
                        column: x => x.QualityParameterId,
                        principalTable: "QualityParameters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_DefaultQualityPlanId",
                table: "InventoryItems",
                column: "DefaultQualityPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_QualityPlanId",
                table: "Assets",
                column: "QualityPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_AffiliateId_InspectedAt",
                table: "QualityInspections",
                columns: new[] { "AffiliateId", "InspectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_AssetId_InspectedAt",
                table: "QualityInspections",
                columns: new[] { "AssetId", "InspectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_DoneByTeamMemberId",
                table: "QualityInspections",
                column: "DoneByTeamMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_InventoryLotId",
                table: "QualityInspections",
                column: "InventoryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_QualityPlanId",
                table: "QualityInspections",
                column: "QualityPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_VehicleId_InspectedAt",
                table: "QualityInspections",
                columns: new[] { "VehicleId", "InspectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QualityParameters_QualityPlanId_SortOrder",
                table: "QualityParameters",
                columns: new[] { "QualityPlanId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_QualityPlans_AffiliateId_IsActive",
                table: "QualityPlans",
                columns: new[] { "AffiliateId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_QualityPlans_InventoryItemId",
                table: "QualityPlans",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_QualityReadings_QualityInspectionId_QualityParameterId",
                table: "QualityReadings",
                columns: new[] { "QualityInspectionId", "QualityParameterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QualityReadings_QualityParameterId",
                table: "QualityReadings",
                column: "QualityParameterId");

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_QualityPlans_QualityPlanId",
                table: "Assets",
                column: "QualityPlanId",
                principalTable: "QualityPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryItems_QualityPlans_DefaultQualityPlanId",
                table: "InventoryItems",
                column: "DefaultQualityPlanId",
                principalTable: "QualityPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_QualityPlans_QualityPlanId",
                table: "Assets");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryItems_QualityPlans_DefaultQualityPlanId",
                table: "InventoryItems");

            migrationBuilder.DropTable(
                name: "QualityReadings");

            migrationBuilder.DropTable(
                name: "QualityInspections");

            migrationBuilder.DropTable(
                name: "QualityParameters");

            migrationBuilder.DropTable(
                name: "QualityPlans");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_DefaultQualityPlanId",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "IX_Assets_QualityPlanId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "DefaultQualityPlanId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "QualityPlanId",
                table: "Assets");
        }
    }
}
