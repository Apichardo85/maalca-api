using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFleetFuelAndOdometer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CostPerDistance",
                table: "Vehicles",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Odometer",
                table: "Vehicles",
                type: "numeric(12,1)",
                precision: 12,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OdometerUnit",
                table: "Vehicles",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                defaultValue: "km");

            migrationBuilder.AddColumn<Guid>(
                name: "RouteId",
                table: "Expenses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VehicleId",
                table: "Expenses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OdometerEnd",
                table: "DeliveryRoutes",
                type: "numeric(12,1)",
                precision: 12,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OdometerStart",
                table: "DeliveryRoutes",
                type: "numeric(12,1)",
                precision: 12,
                scale: 1,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FuelEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RouteId = table.Column<Guid>(type: "uuid", nullable: true),
                    TeamMemberId = table.Column<Guid>(type: "uuid", nullable: true),
                    FilledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Unit = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    TotalCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Odometer = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: true),
                    ReceiptUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ExpenseId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuelEntries", x => x.Id);
                    table.CheckConstraint("CK_FuelEntry_Unit", "\"Unit\" IN ('l', 'gal')");
                    table.ForeignKey(
                        name: "FK_FuelEntries_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FuelEntries_DeliveryRoutes_RouteId",
                        column: x => x.RouteId,
                        principalTable: "DeliveryRoutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_FuelEntries_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_FuelEntries_TeamMembers_TeamMemberId",
                        column: x => x.TeamMemberId,
                        principalTable: "TeamMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_FuelEntries_Vehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "Vehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vehicle_OdometerUnit",
                table: "Vehicles",
                sql: "\"OdometerUnit\" IN ('km', 'mi')");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_RouteId",
                table: "Expenses",
                column: "RouteId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_VehicleId",
                table: "Expenses",
                column: "VehicleId");

            migrationBuilder.CreateIndex(
                name: "IX_FuelEntries_AffiliateId_FilledAt",
                table: "FuelEntries",
                columns: new[] { "AffiliateId", "FilledAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FuelEntries_ExpenseId",
                table: "FuelEntries",
                column: "ExpenseId",
                unique: true,
                filter: "\"ExpenseId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FuelEntries_RouteId",
                table: "FuelEntries",
                column: "RouteId");

            migrationBuilder.CreateIndex(
                name: "IX_FuelEntries_TeamMemberId",
                table: "FuelEntries",
                column: "TeamMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_FuelEntries_VehicleId",
                table: "FuelEntries",
                column: "VehicleId");

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_DeliveryRoutes_RouteId",
                table: "Expenses",
                column: "RouteId",
                principalTable: "DeliveryRoutes",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_Vehicles_VehicleId",
                table: "Expenses",
                column: "VehicleId",
                principalTable: "Vehicles",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_DeliveryRoutes_RouteId",
                table: "Expenses");

            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_Vehicles_VehicleId",
                table: "Expenses");

            migrationBuilder.DropTable(
                name: "FuelEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vehicle_OdometerUnit",
                table: "Vehicles");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_RouteId",
                table: "Expenses");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_VehicleId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "CostPerDistance",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "Odometer",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "OdometerUnit",
                table: "Vehicles");

            migrationBuilder.DropColumn(
                name: "RouteId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "OdometerEnd",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "OdometerStart",
                table: "DeliveryRoutes");
        }
    }
}
