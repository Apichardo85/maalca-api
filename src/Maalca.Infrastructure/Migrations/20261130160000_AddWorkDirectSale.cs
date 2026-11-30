using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Venta directa de obras: precio del EPUB en la obra (columna que admite null) y la tabla de compras.
    /// Solo agrega. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130160000_AddWorkDirectSale")]
    public partial class AddWorkDirectSale : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""EbookPriceUsd"" numeric(10,2) NULL;

CREATE TABLE IF NOT EXISTS ""WorkPurchases"" (
    ""Id"" uuid NOT NULL,
    ""WorkId"" uuid NOT NULL,
    ""SellerAffiliateId"" uuid NOT NULL,
    ""AuthorAffiliateId"" uuid NOT NULL,
    ""Format"" character varying(20) NOT NULL DEFAULT 'ebook',
    ""Status"" character varying(20) NOT NULL DEFAULT 'pending',
    ""Amount"" numeric(10,2) NOT NULL,
    ""Currency"" character varying(3) NOT NULL DEFAULT 'USD',
    ""BuyerName"" character varying(200) NULL,
    ""BuyerEmail"" character varying(256) NOT NULL,
    ""Language"" character varying(5) NOT NULL DEFAULT 'es',
    ""StripeCheckoutSessionId"" character varying(255) NULL,
    ""StripePaymentIntentId"" character varying(255) NULL,
    ""PaidAt"" timestamp with time zone NULL,
    ""RefundedAt"" timestamp with time zone NULL,
    ""DownloadCount"" integer NOT NULL DEFAULT 0,
    ""LastDownloadAt"" timestamp with time zone NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_WorkPurchases"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_WorkPurchases_Works_WorkId"" FOREIGN KEY (""WorkId"") REFERENCES ""Works"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_WorkPurchases_Affiliates_SellerAffiliateId"" FOREIGN KEY (""SellerAffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_WorkPurchases_StripeCheckoutSessionId"" ON ""WorkPurchases"" (""StripeCheckoutSessionId"") WHERE ""StripeCheckoutSessionId"" IS NOT NULL;
CREATE INDEX IF NOT EXISTS ""IX_WorkPurchases_StripePaymentIntentId"" ON ""WorkPurchases"" (""StripePaymentIntentId"");
CREATE INDEX IF NOT EXISTS ""IX_WorkPurchases_SellerAffiliateId_Status_CreatedAt"" ON ""WorkPurchases"" (""SellerAffiliateId"", ""Status"", ""CreatedAt"");
CREATE INDEX IF NOT EXISTS ""IX_WorkPurchases_WorkId_Status"" ON ""WorkPurchases"" (""WorkId"", ""Status"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS ""WorkPurchases""; ALTER TABLE ""Works"" DROP COLUMN IF EXISTS ""EbookPriceUsd"";");
        }
    }
}
