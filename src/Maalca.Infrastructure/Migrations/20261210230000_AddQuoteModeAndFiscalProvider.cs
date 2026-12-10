using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Modo cotización de la tienda + proveedor fiscal configurable. Todo aditivo e idempotente y apagado por defecto:
    /// - Affiliates.StoreSaleMode ('buy' = como hoy) y StoreQuoteShowPrices.
    /// - InventoryItems.PriceOnRequest (false = como hoy) y Specs (ficha técnica en JSON).
    /// - ProductDocuments (fichas, registros sanitarios, certificados por producto).
    /// - ProposalItems (líneas de cotización) y Proposals.Source/StoreCustomerId/Subtotal/Tax.
    /// - Orders.ProposalId (índice único parcial: una cotización genera a lo sumo un pedido).
    /// - StoreCustomers.CustomerId (cuenta de tienda ↔ cliente del CRM por llave). La migración NO rellena datos;
    ///   el backfill está aparte en scripts/sql/ para revisarlo antes de correrlo. Mientras tanto el código enlaza
    ///   la llave la primera vez que la necesita.
    /// - FiscalProfiles.Provider y ElectronicInvoices.Provider con default 'alanube' (todo lo existente queda en Alanube).
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261210230000_AddQuoteModeAndFiscalProvider")]
    public partial class AddQuoteModeAndFiscalProvider : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""StoreSaleMode"" character varying(10) NOT NULL DEFAULT 'buy';
ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""StoreQuoteShowPrices"" boolean NOT NULL DEFAULT TRUE;

ALTER TABLE ""InventoryItems"" ADD COLUMN IF NOT EXISTS ""PriceOnRequest"" boolean NOT NULL DEFAULT FALSE;
ALTER TABLE ""InventoryItems"" ADD COLUMN IF NOT EXISTS ""Specs"" text NULL;

CREATE TABLE IF NOT EXISTS ""ProductDocuments"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""InventoryItemId"" uuid NOT NULL,
    ""Kind"" character varying(30) NOT NULL,
    ""Name"" character varying(200) NOT NULL,
    ""NameEn"" character varying(200) NULL,
    ""Url"" character varying(1000) NOT NULL,
    ""ExpiresAt"" date NULL,
    ""IsPublic"" boolean NOT NULL DEFAULT TRUE,
    ""SortOrder"" integer NOT NULL DEFAULT 0,
    ""IsDemo"" boolean NOT NULL DEFAULT FALSE,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ProductDocuments"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ProductDocuments_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_ProductDocuments_InventoryItems_InventoryItemId"" FOREIGN KEY (""InventoryItemId"") REFERENCES ""InventoryItems"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_ProductDocuments_InventoryItemId"" ON ""ProductDocuments"" (""InventoryItemId"");
CREATE INDEX IF NOT EXISTS ""IX_ProductDocuments_AffiliateId_InventoryItemId"" ON ""ProductDocuments"" (""AffiliateId"", ""InventoryItemId"");
CREATE INDEX IF NOT EXISTS ""IX_ProductDocuments_AffiliateId_ExpiresAt"" ON ""ProductDocuments"" (""AffiliateId"", ""ExpiresAt"");

ALTER TABLE ""Proposals"" ADD COLUMN IF NOT EXISTS ""Source"" character varying(20) NOT NULL DEFAULT 'manual';
ALTER TABLE ""Proposals"" ADD COLUMN IF NOT EXISTS ""StoreCustomerId"" uuid NULL;
ALTER TABLE ""Proposals"" ADD COLUMN IF NOT EXISTS ""Subtotal"" numeric(18,2) NULL;
ALTER TABLE ""Proposals"" ADD COLUMN IF NOT EXISTS ""Tax"" numeric(18,2) NULL;
CREATE INDEX IF NOT EXISTS ""IX_Proposals_StoreCustomerId"" ON ""Proposals"" (""StoreCustomerId"");
CREATE INDEX IF NOT EXISTS ""IX_Proposals_AffiliateId_Source_Status"" ON ""Proposals"" (""AffiliateId"", ""Source"", ""Status"");

CREATE TABLE IF NOT EXISTS ""ProposalItems"" (
    ""Id"" uuid NOT NULL,
    ""ProposalId"" uuid NOT NULL,
    ""InventoryItemId"" uuid NULL,
    ""Description"" character varying(300) NOT NULL,
    ""Quantity"" numeric(18,3) NOT NULL DEFAULT 1,
    ""UnitPrice"" numeric(18,2) NOT NULL DEFAULT 0,
    ""DiscountPercent"" numeric(5,2) NOT NULL DEFAULT 0,
    ""TaxRate"" numeric(6,3) NOT NULL DEFAULT 0,
    ""LineTotal"" numeric(18,2) NOT NULL DEFAULT 0,
    ""SortOrder"" integer NOT NULL DEFAULT 0,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ProposalItems"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ProposalItems_Proposals_ProposalId"" FOREIGN KEY (""ProposalId"") REFERENCES ""Proposals"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_ProposalItems_InventoryItems_InventoryItemId"" FOREIGN KEY (""InventoryItemId"") REFERENCES ""InventoryItems"" (""Id"") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ProposalItems_ProposalId_SortOrder"" ON ""ProposalItems"" (""ProposalId"", ""SortOrder"");
CREATE INDEX IF NOT EXISTS ""IX_ProposalItems_InventoryItemId"" ON ""ProposalItems"" (""InventoryItemId"");

ALTER TABLE ""Orders"" ADD COLUMN IF NOT EXISTS ""ProposalId"" uuid NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Orders_ProposalId"" ON ""Orders"" (""ProposalId"") WHERE ""ProposalId"" IS NOT NULL;

ALTER TABLE ""StoreCustomers"" ADD COLUMN IF NOT EXISTS ""CustomerId"" uuid NULL;
CREATE INDEX IF NOT EXISTS ""IX_StoreCustomers_CustomerId"" ON ""StoreCustomers"" (""CustomerId"");

ALTER TABLE ""FiscalProfiles"" ADD COLUMN IF NOT EXISTS ""Provider"" character varying(30) NOT NULL DEFAULT 'alanube';
ALTER TABLE ""ElectronicInvoices"" ADD COLUMN IF NOT EXISTS ""Provider"" character varying(30) NOT NULL DEFAULT 'alanube';

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_Proposals_StoreCustomers_StoreCustomerId') THEN
        ALTER TABLE ""Proposals"" ADD CONSTRAINT ""FK_Proposals_StoreCustomers_StoreCustomerId""
            FOREIGN KEY (""StoreCustomerId"") REFERENCES ""StoreCustomers"" (""Id"") ON DELETE SET NULL;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_StoreCustomers_Customers_CustomerId') THEN
        ALTER TABLE ""StoreCustomers"" ADD CONSTRAINT ""FK_StoreCustomers_Customers_CustomerId""
            FOREIGN KEY (""CustomerId"") REFERENCES ""Customers"" (""Id"") ON DELETE SET NULL;
    END IF;
END $$;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
