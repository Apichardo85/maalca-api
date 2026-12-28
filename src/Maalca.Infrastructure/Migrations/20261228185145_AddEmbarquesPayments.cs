using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEmbarquesPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PaymentAmount",
                table: "Deliveries",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentConfirmedAt",
                table: "Deliveries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaymentConfirmedByMapId",
                table: "Deliveries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentProofPath",
                table: "Deliveries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReference",
                table: "Deliveries",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Surcharge",
                table: "Deliveries",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_CreatedAt",
                table: "NotificationDeliveries",
                column: "CreatedAt",
                filter: "\"SentAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_PaymentConfirmedByMapId",
                table: "Deliveries",
                column: "PaymentConfirmedByMapId");

            migrationBuilder.AddForeignKey(
                name: "FK_Deliveries_UserAffiliateMaps_PaymentConfirmedByMapId",
                table: "Deliveries",
                column: "PaymentConfirmedByMapId",
                principalTable: "UserAffiliateMaps",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Deliveries_UserAffiliateMaps_PaymentConfirmedByMapId",
                table: "Deliveries");

            migrationBuilder.DropIndex(
                name: "IX_NotificationDeliveries_CreatedAt",
                table: "NotificationDeliveries");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_PaymentConfirmedByMapId",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PaymentAmount",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PaymentConfirmedAt",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PaymentConfirmedByMapId",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PaymentProofPath",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PaymentReference",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "Surcharge",
                table: "Deliveries");
        }
    }
}
