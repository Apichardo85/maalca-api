using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Historial de configuración (Fase 2 del helpdesk): ChangeSets (quién, cuándo, desde qué solicitud de
    /// soporte) y ChangeRecords (valor anterior y nuevo de cada registro [Versioned]). Además, la solicitud de
    /// soporte desde la que se abre el modo soporte (UserAffiliateMaps y AdminImpersonationLogs).
    /// Solo AGREGA: dos tablas, dos columnas que admiten null, índices y llaves. Escrita a mano e idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261128200000_AddChangeHistory")]
    public partial class AddChangeHistory : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""ChangeSets"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""ActorUserId"" character varying(64) NULL,
    ""ActorEmail"" character varying(256) NULL,
    ""ActorKind"" character varying(10) NOT NULL DEFAULT 'system',
    ""SupportTicketId"" uuid NULL,
    ""RevertOfChangeSetId"" uuid NULL,
    ""RevertedAt"" timestamp with time zone NULL,
    ""RevertedBy"" character varying(256) NULL,
    ""RevertedByChangeSetId"" uuid NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ChangeSets"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ChangeSets_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_ChangeSets_SupportTickets_SupportTicketId"" FOREIGN KEY (""SupportTicketId"") REFERENCES ""SupportTickets"" (""Id"") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ChangeSets_AffiliateId_CreatedAt"" ON ""ChangeSets"" (""AffiliateId"", ""CreatedAt"");
CREATE INDEX IF NOT EXISTS ""IX_ChangeSets_SupportTicketId"" ON ""ChangeSets"" (""SupportTicketId"");

CREATE TABLE IF NOT EXISTS ""ChangeRecords"" (
    ""Id"" uuid NOT NULL,
    ""ChangeSetId"" uuid NOT NULL,
    ""EntityType"" character varying(80) NOT NULL,
    ""EntityId"" uuid NOT NULL,
    ""EntityName"" character varying(200) NULL,
    ""Operation"" character varying(10) NOT NULL,
    ""BeforeJson"" text NULL,
    ""AfterJson"" text NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ChangeRecords"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ChangeRecords_ChangeSets_ChangeSetId"" FOREIGN KEY (""ChangeSetId"") REFERENCES ""ChangeSets"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_ChangeRecords_ChangeSetId"" ON ""ChangeRecords"" (""ChangeSetId"");
CREATE INDEX IF NOT EXISTS ""IX_ChangeRecords_EntityType_EntityId"" ON ""ChangeRecords"" (""EntityType"", ""EntityId"");

ALTER TABLE ""UserAffiliateMaps"" ADD COLUMN IF NOT EXISTS ""SupportTicketId"" uuid NULL;
ALTER TABLE ""AdminImpersonationLogs"" ADD COLUMN IF NOT EXISTS ""SupportTicketId"" uuid NULL;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""AdminImpersonationLogs"" DROP COLUMN IF EXISTS ""SupportTicketId"";
ALTER TABLE ""UserAffiliateMaps"" DROP COLUMN IF EXISTS ""SupportTicketId"";
DROP TABLE IF EXISTS ""ChangeRecords"";
DROP TABLE IF EXISTS ""ChangeSets"";
");
        }
    }
}
