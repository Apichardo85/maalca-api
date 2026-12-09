using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Registro de servicios (ver ServiceLog.cs): cinco tablas nuevas, más Causas.CurrentAmountUpdatedAt
    /// (fecha del último cambio del monto recaudado). Todo aditivo e idempotente: ningún negocio cambia
    /// hasta que configure servicios o edite el monto de una causa.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261209150000_AddServiceLog")]
    public partial class AddServiceLog : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""Causas"" ADD COLUMN IF NOT EXISTS ""CurrentAmountUpdatedAt"" timestamp with time zone NULL;

CREATE TABLE IF NOT EXISTS ""ServiceCategoryGroups"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""Name"" character varying(80) NOT NULL,
    ""NameEn"" character varying(80) NULL,
    ""SortOrder"" integer NOT NULL DEFAULT 0,
    ""IsDemo"" boolean NOT NULL DEFAULT FALSE,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_ServiceCategoryGroups"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ServiceCategoryGroups_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_ServiceCategoryGroups_AffiliateId_SortOrder"" ON ""ServiceCategoryGroups"" (""AffiliateId"", ""SortOrder"");

CREATE TABLE IF NOT EXISTS ""ServiceCategories"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""GroupId"" uuid NOT NULL,
    ""Name"" character varying(80) NOT NULL,
    ""NameEn"" character varying(80) NULL,
    ""SortOrder"" integer NOT NULL DEFAULT 0,
    ""IsActive"" boolean NOT NULL DEFAULT TRUE,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_ServiceCategories"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ServiceCategories_ServiceCategoryGroups_GroupId"" FOREIGN KEY (""GroupId"") REFERENCES ""ServiceCategoryGroups"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_ServiceCategories_GroupId_SortOrder"" ON ""ServiceCategories"" (""GroupId"", ""SortOrder"");

CREATE TABLE IF NOT EXISTS ""ServiceTypes"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""Name"" character varying(120) NOT NULL,
    ""NameEn"" character varying(120) NULL,
    ""Unit"" character varying(20) NOT NULL,
    ""CategoryGroupId"" uuid NULL,
    ""CommunityProgramId"" uuid NULL,
    ""TracksRepeats"" boolean NOT NULL DEFAULT FALSE,
    ""IsPublicCounter"" boolean NOT NULL DEFAULT FALSE,
    ""SortOrder"" integer NOT NULL DEFAULT 0,
    ""IsActive"" boolean NOT NULL DEFAULT TRUE,
    ""IsDemo"" boolean NOT NULL DEFAULT FALSE,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_ServiceTypes"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ServiceTypes_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_ServiceTypes_ServiceCategoryGroups_CategoryGroupId"" FOREIGN KEY (""CategoryGroupId"") REFERENCES ""ServiceCategoryGroups"" (""Id"") ON DELETE SET NULL,
    CONSTRAINT ""FK_ServiceTypes_CommunityPrograms_CommunityProgramId"" FOREIGN KEY (""CommunityProgramId"") REFERENCES ""CommunityPrograms"" (""Id"") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ServiceTypes_AffiliateId_SortOrder"" ON ""ServiceTypes"" (""AffiliateId"", ""SortOrder"");
CREATE INDEX IF NOT EXISTS ""IX_ServiceTypes_CategoryGroupId"" ON ""ServiceTypes"" (""CategoryGroupId"");
CREATE INDEX IF NOT EXISTS ""IX_ServiceTypes_CommunityProgramId"" ON ""ServiceTypes"" (""CommunityProgramId"");

CREATE TABLE IF NOT EXISTS ""ServiceSessions"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""ServiceTypeId"" uuid NOT NULL,
    ""ServiceDate"" date NOT NULL,
    ""OpenedAt"" timestamp with time zone NOT NULL,
    ""ClosedAt"" timestamp with time zone NULL,
    ""Notes"" character varying(500) NULL,
    ""OpenedByMapId"" uuid NULL,
    ""IsDemo"" boolean NOT NULL DEFAULT FALSE,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_ServiceSessions"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ServiceSessions_ServiceTypes_ServiceTypeId"" FOREIGN KEY (""ServiceTypeId"") REFERENCES ""ServiceTypes"" (""Id"") ON DELETE RESTRICT,
    CONSTRAINT ""FK_ServiceSessions_UserAffiliateMaps_OpenedByMapId"" FOREIGN KEY (""OpenedByMapId"") REFERENCES ""UserAffiliateMaps"" (""Id"") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ServiceSessions_AffiliateId_ServiceDate"" ON ""ServiceSessions"" (""AffiliateId"", ""ServiceDate"");
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ServiceSessions_ServiceTypeId_ServiceDate"" ON ""ServiceSessions"" (""ServiceTypeId"", ""ServiceDate"");
CREATE INDEX IF NOT EXISTS ""IX_ServiceSessions_OpenedByMapId"" ON ""ServiceSessions"" (""OpenedByMapId"");

CREATE TABLE IF NOT EXISTS ""ServiceCounts"" (
    ""Id"" uuid NOT NULL,
    ""SessionId"" uuid NOT NULL,
    ""CategoryId"" uuid NULL,
    ""Count"" integer NOT NULL DEFAULT 0,
    ""Repeats"" integer NOT NULL DEFAULT 0,
    ""ClientUpdatedAt"" timestamp with time zone NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ServiceCounts"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ServiceCounts_ServiceSessions_SessionId"" FOREIGN KEY (""SessionId"") REFERENCES ""ServiceSessions"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_ServiceCounts_ServiceCategories_CategoryId"" FOREIGN KEY (""CategoryId"") REFERENCES ""ServiceCategories"" (""Id"") ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ServiceCounts_SessionId_CategoryId"" ON ""ServiceCounts"" (""SessionId"", ""CategoryId"") WHERE ""CategoryId"" IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ServiceCounts_SessionId_Total"" ON ""ServiceCounts"" (""SessionId"") WHERE ""CategoryId"" IS NULL;
CREATE INDEX IF NOT EXISTS ""IX_ServiceCounts_CategoryId"" ON ""ServiceCounts"" (""CategoryId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
