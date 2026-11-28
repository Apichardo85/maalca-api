using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Vista de impacto (Fase 3 del helpdesk): nivel de impacto de cada guardado (ChangeSets.ImpactLevel), nivel típico
    /// y tokens estimados por tipo de solicitud, y la marca de "escalada" en la solicitud. Solo AGREGA columnas con
    /// default; los tipos iniciales reciben su nivel solo si nadie los ha editado (siguen en el default). Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261128220000_AddImpactLevels")]
    public partial class AddImpactLevels : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""ChangeSets"" ADD COLUMN IF NOT EXISTS ""ImpactLevel"" character varying(10) NOT NULL DEFAULT 'green';
ALTER TABLE ""SupportRequestTypes"" ADD COLUMN IF NOT EXISTS ""ImpactLevel"" character varying(10) NOT NULL DEFAULT 'green';
ALTER TABLE ""SupportRequestTypes"" ADD COLUMN IF NOT EXISTS ""EstimatedTokens"" integer NOT NULL DEFAULT 0;
ALTER TABLE ""SupportTickets"" ADD COLUMN IF NOT EXISTS ""Escalated"" boolean NOT NULL DEFAULT false;
ALTER TABLE ""SupportTickets"" ADD COLUMN IF NOT EXISTS ""EscalatedAt"" timestamp with time zone NULL;
CREATE INDEX IF NOT EXISTS ""IX_SupportTickets_Escalated"" ON ""SupportTickets"" (""Escalated"") WHERE ""Escalated"";

UPDATE ""SupportRequestTypes"" SET ""ImpactLevel"" = 'yellow' WHERE ""Key"" IN ('logo', 'other') AND ""ImpactLevel"" = 'green' AND ""UpdatedAt"" IS NULL;
UPDATE ""SupportRequestTypes"" SET ""ImpactLevel"" = 'yellow', ""EstimatedTokens"" = 20000 WHERE ""Key"" = 'commercial' AND ""ImpactLevel"" = 'green' AND ""UpdatedAt"" IS NULL;
UPDATE ""SupportRequestTypes"" SET ""ImpactLevel"" = 'red' WHERE ""Key"" = 'new_feature' AND ""ImpactLevel"" = 'green' AND ""UpdatedAt"" IS NULL;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP INDEX IF EXISTS ""IX_SupportTickets_Escalated"";
ALTER TABLE ""SupportTickets"" DROP COLUMN IF EXISTS ""EscalatedAt"";
ALTER TABLE ""SupportTickets"" DROP COLUMN IF EXISTS ""Escalated"";
ALTER TABLE ""SupportRequestTypes"" DROP COLUMN IF EXISTS ""EstimatedTokens"";
ALTER TABLE ""SupportRequestTypes"" DROP COLUMN IF EXISTS ""ImpactLevel"";
ALTER TABLE ""ChangeSets"" DROP COLUMN IF EXISTS ""ImpactLevel"";
");
        }
    }
}
