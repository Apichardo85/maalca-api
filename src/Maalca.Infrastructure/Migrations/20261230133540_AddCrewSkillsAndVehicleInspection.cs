using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCrewSkillsAndVehicleInspection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "InspectionPlanId",
                table: "Vehicles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PreDepartureInspectionId",
                table: "DeliveryRoutes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Skills",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Skills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Skills_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerRequirements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerSiteId = table.Column<Guid>(type: "uuid", nullable: true),
                    SkillId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerRequirements_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerRequirements_CustomerSites_CustomerSiteId",
                        column: x => x.CustomerSiteId,
                        principalTable: "CustomerSites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerRequirements_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerRequirements_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TeamMemberSkills",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamMemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    SkillId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamMemberSkills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeamMemberSkills_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TeamMemberSkills_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TeamMemberSkills_TeamMembers_TeamMemberId",
                        column: x => x.TeamMemberId,
                        principalTable: "TeamMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vehicles_InspectionPlanId",
                table: "Vehicles",
                column: "InspectionPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryRoutes_PreDepartureInspectionId",
                table: "DeliveryRoutes",
                column: "PreDepartureInspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerRequirements_AffiliateId",
                table: "CustomerRequirements",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerRequirements_CustomerId_CustomerSiteId_SkillId",
                table: "CustomerRequirements",
                columns: new[] { "CustomerId", "CustomerSiteId", "SkillId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerRequirements_CustomerSiteId",
                table: "CustomerRequirements",
                column: "CustomerSiteId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerRequirements_SkillId",
                table: "CustomerRequirements",
                column: "SkillId");

            migrationBuilder.CreateIndex(
                name: "IX_Skills_AffiliateId_Name",
                table: "Skills",
                columns: new[] { "AffiliateId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeamMemberSkills_AffiliateId_SkillId",
                table: "TeamMemberSkills",
                columns: new[] { "AffiliateId", "SkillId" });

            migrationBuilder.CreateIndex(
                name: "IX_TeamMemberSkills_SkillId",
                table: "TeamMemberSkills",
                column: "SkillId");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMemberSkills_TeamMemberId_SkillId",
                table: "TeamMemberSkills",
                columns: new[] { "TeamMemberId", "SkillId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryRoutes_QualityInspections_PreDepartureInspectionId",
                table: "DeliveryRoutes",
                column: "PreDepartureInspectionId",
                principalTable: "QualityInspections",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Vehicles_QualityPlans_InspectionPlanId",
                table: "Vehicles",
                column: "InspectionPlanId",
                principalTable: "QualityPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryRoutes_QualityInspections_PreDepartureInspectionId",
                table: "DeliveryRoutes");

            migrationBuilder.DropForeignKey(
                name: "FK_Vehicles_QualityPlans_InspectionPlanId",
                table: "Vehicles");

            migrationBuilder.DropTable(
                name: "CustomerRequirements");

            migrationBuilder.DropTable(
                name: "TeamMemberSkills");

            migrationBuilder.DropTable(
                name: "Skills");

            migrationBuilder.DropIndex(
                name: "IX_Vehicles_InspectionPlanId",
                table: "Vehicles");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryRoutes_PreDepartureInspectionId",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "InspectionPlanId",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "PreDepartureInspectionId",
                table: "DeliveryRoutes");
        }
    }
}
