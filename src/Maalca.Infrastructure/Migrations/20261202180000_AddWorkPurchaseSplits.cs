using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Reparto al momento de ventas directas de obras de un sello: modo de cobro y base del reparto en la compra,
    /// partes (autor / sello) con su transferencia de Stripe, y si la cuenta conectada puede recibir
    /// transferencias. Solo agrega. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202180000_AddWorkPurchaseSplits")]
    public partial class AddWorkPurchaseSplits : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""PaymentMode"" character varying(10) NOT NULL DEFAULT 'direct';
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""StripeChargeId"" character varying(255) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""StripeFeeUsd"" numeric(10,2) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""SplitNetUsd"" numeric(10,2) NULL;
ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""StripeConnectTransfersEnabled"" boolean NOT NULL DEFAULT false;

CREATE TABLE IF NOT EXISTS ""WorkPurchaseSplits"" (
    ""Id"" uuid NOT NULL,
    ""PurchaseId"" uuid NOT NULL,
    ""Party"" character varying(10) NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""Amount"" numeric(10,2) NOT NULL,
    ""Percent"" numeric(5,2) NULL,
    ""Status"" character varying(10) NOT NULL,
    ""StripeTransferId"" character varying(255) NULL,
    ""Error"" character varying(500) NULL,
    ""SentAt"" timestamp with time zone NULL,
    ""ReversedAt"" timestamp with time zone NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_WorkPurchaseSplits"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_WorkPurchaseSplits_WorkPurchases_PurchaseId"" FOREIGN KEY (""PurchaseId"") REFERENCES ""WorkPurchases"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_WorkPurchaseSplits_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_WorkPurchaseSplits_PurchaseId_Party"" ON ""WorkPurchaseSplits"" (""PurchaseId"", ""Party"");
CREATE INDEX IF NOT EXISTS ""IX_WorkPurchaseSplits_AffiliateId"" ON ""WorkPurchaseSplits"" (""AffiliateId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
