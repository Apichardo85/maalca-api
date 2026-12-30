using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RegisteredByMapId",
                table: "Deliveries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RouteTemplateStops_AffiliateId",
                table: "RouteTemplateStops",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_RouteStopLines_AffiliateId",
                table: "RouteStopLines",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PriceListId",
                table: "Orders",
                column: "PriceListId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_ShippingMethodId",
                table: "Orders",
                column: "ShippingMethodId");

            // NOT VALID: el CHECK rige para lo que se escriba desde ahora sin revisar filas viejas (en staging hay
            // un pedido con el nombre que copiaba ShipmentService). Validarlo luego: ALTER TABLE ... VALIDATE CONSTRAINT.
            migrationBuilder.Sql(
                "ALTER TABLE \"Orders\" ADD CONSTRAINT \"CK_Orders_ShippingCarrier\" " +
                "CHECK (\"ShippingCarrier\" IS NULL OR \"ShippingCarrier\" IN ('usps','ups','fedex','dhl','other')) NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_ReplacedByInvoiceId",
                table: "Invoices",
                column: "ReplacedByInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_ReplacesInvoiceId",
                table: "Invoices",
                column: "ReplacesInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryItems_ItemId",
                table: "DeliveryItems",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_InvoiceId",
                table: "Deliveries",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_PaymentId",
                table: "Deliveries",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_RegisteredByMapId",
                table: "Deliveries",
                column: "RegisteredByMapId");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_PriceListId",
                table: "Customers",
                column: "PriceListId");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_RouteId",
                table: "Customers",
                column: "RouteId");

            migrationBuilder.CreateIndex(
                name: "IX_ContainerMovements_DeliveryId",
                table: "ContainerMovements",
                column: "DeliveryId");

            migrationBuilder.AddForeignKey(
                name: "FK_ContainerMovements_Deliveries_DeliveryId",
                table: "ContainerMovements",
                column: "DeliveryId",
                principalTable: "Deliveries",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_PriceLists_PriceListId",
                table: "Customers",
                column: "PriceListId",
                principalTable: "PriceLists",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_RouteTemplates_RouteId",
                table: "Customers",
                column: "RouteId",
                principalTable: "RouteTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Deliveries_Affiliates_AffiliateId",
                table: "Deliveries",
                column: "AffiliateId",
                principalTable: "Affiliates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Deliveries_Invoices_InvoiceId",
                table: "Deliveries",
                column: "InvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Deliveries_Payments_PaymentId",
                table: "Deliveries",
                column: "PaymentId",
                principalTable: "Payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Deliveries_UserAffiliateMaps_RegisteredByMapId",
                table: "Deliveries",
                column: "RegisteredByMapId",
                principalTable: "UserAffiliateMaps",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryItems_InventoryItems_ItemId",
                table: "DeliveryItems",
                column: "ItemId",
                principalTable: "InventoryItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryRoutes_RouteTemplates_TemplateId",
                table: "DeliveryRoutes",
                column: "TemplateId",
                principalTable: "RouteTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_Expenses_SourceExpenseId",
                table: "Expenses",
                column: "SourceExpenseId",
                principalTable: "Expenses",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_Invoices_ReplacedByInvoiceId",
                table: "Invoices",
                column: "ReplacedByInvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_Invoices_ReplacesInvoiceId",
                table: "Invoices",
                column: "ReplacesInvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Customers_CustomerId",
                table: "Orders",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_PriceLists_PriceListId",
                table: "Orders",
                column: "PriceListId",
                principalTable: "PriceLists",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Proposals_ProposalId",
                table: "Orders",
                column: "ProposalId",
                principalTable: "Proposals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_ShippingMethods_ShippingMethodId",
                table: "Orders",
                column: "ShippingMethodId",
                principalTable: "ShippingMethods",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_StoreCustomers_StoreCustomerId",
                table: "Orders",
                column: "StoreCustomerId",
                principalTable: "StoreCustomers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteStopLines_Affiliates_AffiliateId",
                table: "RouteStopLines",
                column: "AffiliateId",
                principalTable: "Affiliates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteStops_Affiliates_AffiliateId",
                table: "RouteStops",
                column: "AffiliateId",
                principalTable: "Affiliates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteTemplateStops_Affiliates_AffiliateId",
                table: "RouteTemplateStops",
                column: "AffiliateId",
                principalTable: "Affiliates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_VehiclePositions_Affiliates_AffiliateId",
                table: "VehiclePositions",
                column: "AffiliateId",
                principalTable: "Affiliates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_VehiclePositions_DeliveryRoutes_RouteId",
                table: "VehiclePositions",
                column: "RouteId",
                principalTable: "DeliveryRoutes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ContainerMovements_Deliveries_DeliveryId",
                table: "ContainerMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_Customers_PriceLists_PriceListId",
                table: "Customers");

            migrationBuilder.DropForeignKey(
                name: "FK_Customers_RouteTemplates_RouteId",
                table: "Customers");

            migrationBuilder.DropForeignKey(
                name: "FK_Deliveries_Affiliates_AffiliateId",
                table: "Deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_Deliveries_Invoices_InvoiceId",
                table: "Deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_Deliveries_Payments_PaymentId",
                table: "Deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_Deliveries_UserAffiliateMaps_RegisteredByMapId",
                table: "Deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryItems_InventoryItems_ItemId",
                table: "DeliveryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryRoutes_RouteTemplates_TemplateId",
                table: "DeliveryRoutes");

            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_Expenses_SourceExpenseId",
                table: "Expenses");

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_Invoices_ReplacedByInvoiceId",
                table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_Invoices_ReplacesInvoiceId",
                table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Customers_CustomerId",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_PriceLists_PriceListId",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Proposals_ProposalId",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_ShippingMethods_ShippingMethodId",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_StoreCustomers_StoreCustomerId",
                table: "Orders");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteStopLines_Affiliates_AffiliateId",
                table: "RouteStopLines");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteStops_Affiliates_AffiliateId",
                table: "RouteStops");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteTemplateStops_Affiliates_AffiliateId",
                table: "RouteTemplateStops");

            migrationBuilder.DropForeignKey(
                name: "FK_VehiclePositions_Affiliates_AffiliateId",
                table: "VehiclePositions");

            migrationBuilder.DropForeignKey(
                name: "FK_VehiclePositions_DeliveryRoutes_RouteId",
                table: "VehiclePositions");

            migrationBuilder.DropIndex(
                name: "IX_RouteTemplateStops_AffiliateId",
                table: "RouteTemplateStops");

            migrationBuilder.DropIndex(
                name: "IX_RouteStopLines_AffiliateId",
                table: "RouteStopLines");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PriceListId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_ShippingMethodId",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_ShippingCarrier",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_ReplacedByInvoiceId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_ReplacesInvoiceId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryItems_ItemId",
                table: "DeliveryItems");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_InvoiceId",
                table: "Deliveries");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_PaymentId",
                table: "Deliveries");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_RegisteredByMapId",
                table: "Deliveries");

            migrationBuilder.DropIndex(
                name: "IX_Customers_PriceListId",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_Customers_RouteId",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_ContainerMovements_DeliveryId",
                table: "ContainerMovements");

            migrationBuilder.DropColumn(
                name: "RegisteredByMapId",
                table: "Deliveries");
        }
    }
}
