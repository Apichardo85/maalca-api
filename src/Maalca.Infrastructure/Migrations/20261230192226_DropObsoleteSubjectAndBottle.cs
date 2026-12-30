using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DropObsoleteSubjectAndBottle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RouteStops_AffiliateId_SubjectType_SubjectId",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "SubjectId",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "SubjectType",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "BottleId",
                table: "ContainerMovements");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SubjectId",
                table: "RouteStops",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubjectType",
                table: "RouteStops",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BottleId",
                table: "ContainerMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RouteStops_AffiliateId_SubjectType_SubjectId",
                table: "RouteStops",
                columns: new[] { "AffiliateId", "SubjectType", "SubjectId" });
        }
    }
}
