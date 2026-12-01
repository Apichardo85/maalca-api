using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Venta impresa directa (Lulu): edición impresa de la obra y datos de envío/seguimiento en la compra.
    /// Solo agrega (tabla nueva y columnas que admiten null o tienen default). Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261201050000_AddWorkPrintSale")]
    public partial class AddWorkPrintSale : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""WorkPrintEditions"" (
    ""WorkId"" uuid NOT NULL,
    ""InteriorPath"" character varying(300) NULL,
    ""CoverPath"" character varying(300) NULL,
    ""Trim"" character varying(9) NOT NULL DEFAULT '0550X0850',
    ""Paper"" character varying(10) NOT NULL DEFAULT 'cream',
    ""Finish"" character varying(10) NOT NULL DEFAULT 'matte',
    ""PageCount"" integer NULL,
    ""PriceUsd"" numeric(10,2) NULL,
    ""Enabled"" boolean NOT NULL DEFAULT false,
    ""InteriorValidationId"" bigint NULL,
    ""InteriorStatus"" character varying(20) NULL,
    ""CoverValidationId"" bigint NULL,
    ""CoverStatus"" character varying(20) NULL,
    ""Errors"" character varying(4000) NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_WorkPrintEditions"" PRIMARY KEY (""WorkId""),
    CONSTRAINT ""FK_WorkPrintEditions_Works_WorkId"" FOREIGN KEY (""WorkId"") REFERENCES ""Works"" (""Id"") ON DELETE CASCADE
);

ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""Quantity"" integer NOT NULL DEFAULT 1;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipName"" character varying(200) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipStreet1"" character varying(200) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipStreet2"" character varying(200) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipCity"" character varying(120) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipState"" character varying(60) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipPostcode"" character varying(30) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipCountry"" character varying(2) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShipPhone"" character varying(40) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShippingLevel"" character varying(20) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShippingUsd"" numeric(10,2) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""PrintCostUsd"" numeric(10,2) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""LuluPrintJobId"" character varying(40) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""LuluStatus"" character varying(30) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""TrackingUrl"" character varying(500) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""Carrier"" character varying(80) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""FulfillmentError"" character varying(1000) NULL;
ALTER TABLE ""WorkPurchases"" ADD COLUMN IF NOT EXISTS ""ShippedAt"" timestamp with time zone NULL;
CREATE INDEX IF NOT EXISTS ""IX_WorkPurchases_LuluPrintJobId"" ON ""WorkPurchases"" (""LuluPrintJobId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS ""WorkPrintEditions"";");
        }
    }
}
