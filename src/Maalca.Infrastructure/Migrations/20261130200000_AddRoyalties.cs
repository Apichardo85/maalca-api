using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Libro de ventas del sello y pagos de regalías, más el ISBN de la edición impresa en la obra.
    /// Solo agrega (tablas nuevas y una columna que admite null). Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130200000_AddRoyalties")]
    public partial class AddRoyalties : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""PrintIsbn"" character varying(20) NULL;

CREATE TABLE IF NOT EXISTS ""WorkSales"" (
    ""Id"" uuid NOT NULL,
    ""ImprintId"" uuid NOT NULL,
    ""WorkId"" uuid NOT NULL,
    ""AuthorAffiliateId"" uuid NOT NULL,
    ""Channel"" character varying(20) NOT NULL,
    ""Format"" character varying(20) NOT NULL,
    ""Period"" character varying(7) NOT NULL,
    ""Quantity"" integer NOT NULL DEFAULT 0,
    ""GrossAmount"" numeric(12,2) NULL,
    ""NetAmount"" numeric(12,2) NOT NULL,
    ""Currency"" character varying(3) NOT NULL DEFAULT 'USD',
    ""Source"" character varying(20) NOT NULL DEFAULT 'manual',
    ""ImportBatchId"" uuid NULL,
    ""Note"" character varying(500) NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_WorkSales"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_WorkSales_Works_WorkId"" FOREIGN KEY (""WorkId"") REFERENCES ""Works"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_WorkSales_Affiliates_ImprintId"" FOREIGN KEY (""ImprintId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_WorkSales_ImprintId_Period"" ON ""WorkSales"" (""ImprintId"", ""Period"");
CREATE INDEX IF NOT EXISTS ""IX_WorkSales_ImprintId_AuthorAffiliateId"" ON ""WorkSales"" (""ImprintId"", ""AuthorAffiliateId"");
CREATE INDEX IF NOT EXISTS ""IX_WorkSales_ImportBatchId"" ON ""WorkSales"" (""ImportBatchId"");
CREATE INDEX IF NOT EXISTS ""IX_WorkSales_WorkId"" ON ""WorkSales"" (""WorkId"");

CREATE TABLE IF NOT EXISTS ""RoyaltyPayments"" (
    ""Id"" uuid NOT NULL,
    ""ImprintId"" uuid NOT NULL,
    ""AuthorAffiliateId"" uuid NOT NULL,
    ""Amount"" numeric(12,2) NOT NULL,
    ""Currency"" character varying(3) NOT NULL DEFAULT 'USD',
    ""PaidAt"" timestamp with time zone NOT NULL,
    ""Method"" character varying(60) NULL,
    ""Reference"" character varying(120) NULL,
    ""Note"" character varying(500) NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_RoyaltyPayments"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_RoyaltyPayments_Affiliates_ImprintId"" FOREIGN KEY (""ImprintId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_RoyaltyPayments_Affiliates_AuthorAffiliateId"" FOREIGN KEY (""AuthorAffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ""IX_RoyaltyPayments_ImprintId_AuthorAffiliateId"" ON ""RoyaltyPayments"" (""ImprintId"", ""AuthorAffiliateId"");
CREATE INDEX IF NOT EXISTS ""IX_RoyaltyPayments_AuthorAffiliateId"" ON ""RoyaltyPayments"" (""AuthorAffiliateId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS ""RoyaltyPayments""; DROP TABLE IF EXISTS ""WorkSales""; ALTER TABLE ""Works"" DROP COLUMN IF EXISTS ""PrintIsbn"";");
        }
    }
}
