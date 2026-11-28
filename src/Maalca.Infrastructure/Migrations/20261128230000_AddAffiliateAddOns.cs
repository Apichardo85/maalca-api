using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Extras contratados por negocio (AffiliateAddOns): de aquí salen el add-on de soporte del helpdesk y la parte
    /// de extras del MRR. Solo AGREGA una tabla nueva; no toca datos. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261128230000_AddAffiliateAddOns")]
    public partial class AddAffiliateAddOns : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""AffiliateAddOns"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""PlatformAddOnId"" uuid NOT NULL,
    ""Quantity"" integer NOT NULL DEFAULT 1,
    ""MonthlyUsd"" numeric(10,2) NOT NULL DEFAULT 0,
    ""StartedAt"" timestamp with time zone NOT NULL,
    ""EndedAt"" timestamp with time zone NULL,
    ""Notes"" character varying(500) NULL,
    ""CreatedBy"" character varying(256) NULL,
    ""EndedBy"" character varying(256) NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_AffiliateAddOns"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_AffiliateAddOns_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_AffiliateAddOns_PlatformAddOns_PlatformAddOnId"" FOREIGN KEY (""PlatformAddOnId"") REFERENCES ""PlatformAddOns"" (""Id"") ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ""IX_AffiliateAddOns_PlatformAddOnId"" ON ""AffiliateAddOns"" (""PlatformAddOnId"");
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_AffiliateAddOns_AffiliateId_PlatformAddOnId"" ON ""AffiliateAddOns"" (""AffiliateId"", ""PlatformAddOnId"") WHERE ""EndedAt"" IS NULL;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS ""AffiliateAddOns"";");
        }
    }
}
