using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Cobro externo (Zeffy primero): tabla ExternalCheckouts y FK opcional del botón de donar del afiliado.
    /// Solo agrega; la FK arranca en null para todos, así que ningún espacio cambia de comportamiento hasta
    /// que el dueño lo configure. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261208060000_AddExternalCheckouts")]
    public partial class AddExternalCheckouts : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""ExternalCheckouts"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""Provider"" character varying(20) NOT NULL,
    ""FormType"" character varying(40) NOT NULL,
    ""CampaignSlug"" character varying(200) NOT NULL,
    ""Locale"" character varying(10) NULL,
    ""DisplayMode"" character varying(20) NOT NULL,
    ""ProgressSource"" character varying(20) NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ExternalCheckouts"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ExternalCheckouts_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_ExternalCheckouts_AffiliateId"" ON ""ExternalCheckouts"" (""AffiliateId"");

ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""DonationExternalCheckoutId"" uuid NULL;
CREATE INDEX IF NOT EXISTS ""IX_Affiliates_DonationExternalCheckoutId"" ON ""Affiliates"" (""DonationExternalCheckoutId"");
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_Affiliates_ExternalCheckouts_DonationExternalCheckoutId') THEN
        ALTER TABLE ""Affiliates"" ADD CONSTRAINT ""FK_Affiliates_ExternalCheckouts_DonationExternalCheckoutId""
            FOREIGN KEY (""DonationExternalCheckoutId"") REFERENCES ""ExternalCheckouts"" (""Id"") ON DELETE SET NULL;
    END IF;
END $$;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
