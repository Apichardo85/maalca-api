using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Invitaciones por correo de un sello a autores sin espacio, y ajustes de plataforma (sello de
    /// maalca.com/editorial). Solo agrega tablas; no inserta datos. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130180000_AddImprintInvitationsAndPlatformSettings")]
    public partial class AddImprintInvitationsAndPlatformSettings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""ImprintInvitations"" (
    ""Id"" uuid NOT NULL,
    ""ImprintId"" uuid NOT NULL,
    ""Email"" character varying(256) NOT NULL,
    ""Name"" character varying(200) NULL,
    ""RoyaltyEbookPercent"" numeric(5,2) NOT NULL DEFAULT 0,
    ""RoyaltyPrintPercent"" numeric(5,2) NOT NULL DEFAULT 0,
    ""Rights"" character varying(100) NOT NULL DEFAULT 'ebook',
    ""StartsOn"" timestamp with time zone NULL,
    ""EndsOn"" timestamp with time zone NULL,
    ""Notes"" character varying(2000) NULL,
    ""Status"" character varying(20) NOT NULL DEFAULT 'pending',
    ""ClaimedAuthorId"" uuid NULL,
    ""ContractId"" uuid NULL,
    ""ClaimedAt"" timestamp with time zone NULL,
    ""LastSentAt"" timestamp with time zone NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_ImprintInvitations"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ImprintInvitations_Affiliates_ImprintId"" FOREIGN KEY (""ImprintId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_ImprintInvitations_Affiliates_ClaimedAuthorId"" FOREIGN KEY (""ClaimedAuthorId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE SET NULL,
    CONSTRAINT ""FK_ImprintInvitations_ImprintAuthors_ContractId"" FOREIGN KEY (""ContractId"") REFERENCES ""ImprintAuthors"" (""Id"") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ImprintInvitations_ImprintId_Status"" ON ""ImprintInvitations"" (""ImprintId"", ""Status"");
CREATE INDEX IF NOT EXISTS ""IX_ImprintInvitations_ClaimedAuthorId"" ON ""ImprintInvitations"" (""ClaimedAuthorId"");
CREATE INDEX IF NOT EXISTS ""IX_ImprintInvitations_ContractId"" ON ""ImprintInvitations"" (""ContractId"");

CREATE TABLE IF NOT EXISTS ""PlatformSettings"" (
    ""Id"" integer NOT NULL,
    ""EditorialImprintId"" uuid NULL,
    ""UpdatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedBy"" character varying(256) NULL,
    CONSTRAINT ""PK_PlatformSettings"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_PlatformSettings_Affiliates_EditorialImprintId"" FOREIGN KEY (""EditorialImprintId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS ""IX_PlatformSettings_EditorialImprintId"" ON ""PlatformSettings"" (""EditorialImprintId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TABLE IF EXISTS ""ImprintInvitations""; DROP TABLE IF EXISTS ""PlatformSettings"";");
        }
    }
}
