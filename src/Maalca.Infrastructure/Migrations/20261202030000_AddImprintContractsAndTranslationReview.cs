using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Contrato de edición firmado (plantilla por sello + firmas con copia del texto) y revisión humana de
    /// traducciones (revisores por obra e idioma + validación por capítulo). Solo agrega. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202030000_AddImprintContractsAndTranslationReview")]
    public partial class AddImprintContractsAndTranslationReview : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""ImprintContractTemplates"" (
    ""Id"" uuid NOT NULL,
    ""ImprintId"" uuid NOT NULL,
    ""Title"" character varying(200) NOT NULL,
    ""Body"" character varying(30000) NOT NULL,
    ""TitleEn"" character varying(200) NULL,
    ""BodyEn"" character varying(30000) NULL,
    ""SignerName"" character varying(200) NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_ImprintContractTemplates"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ImprintContractTemplates_Affiliates_ImprintId"" FOREIGN KEY (""ImprintId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ImprintContractTemplates_ImprintId"" ON ""ImprintContractTemplates"" (""ImprintId"");

CREATE TABLE IF NOT EXISTS ""ImprintContractSignatures"" (
    ""Id"" uuid NOT NULL,
    ""ContractId"" uuid NOT NULL,
    ""Language"" character varying(5) NOT NULL,
    ""Title"" character varying(200) NOT NULL,
    ""Body"" text NOT NULL,
    ""DocumentHash"" character varying(64) NOT NULL,
    ""SignedByName"" character varying(160) NOT NULL,
    ""SignedByEmail"" character varying(256) NULL,
    ""SignedByUserId"" character varying(100) NULL,
    ""ImprintSignerName"" character varying(200) NULL,
    ""Ip"" character varying(64) NULL,
    ""UserAgent"" character varying(400) NULL,
    ""SignedAt"" timestamp with time zone NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ImprintContractSignatures"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ImprintContractSignatures_ImprintAuthors_ContractId"" FOREIGN KEY (""ContractId"") REFERENCES ""ImprintAuthors"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_ImprintContractSignatures_ContractId_SignedAt"" ON ""ImprintContractSignatures"" (""ContractId"", ""SignedAt"");

CREATE TABLE IF NOT EXISTS ""WorkTranslationReviewers"" (
    ""Id"" uuid NOT NULL,
    ""WorkId"" uuid NOT NULL,
    ""Language"" character varying(5) NOT NULL,
    ""Name"" character varying(160) NOT NULL,
    ""Email"" character varying(256) NOT NULL,
    ""Status"" character varying(20) NOT NULL DEFAULT 'active',
    ""QuotedWords"" integer NOT NULL DEFAULT 0,
    ""PricePer1000Usd"" numeric(10,2) NULL,
    ""QuoteUsd"" numeric(10,2) NULL,
    ""LastSentAt"" timestamp with time zone NULL,
    ""LastSeenAt"" timestamp with time zone NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""CreatedBy"" text NULL,
    ""UpdatedBy"" text NULL,
    CONSTRAINT ""PK_WorkTranslationReviewers"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_WorkTranslationReviewers_Works_WorkId"" FOREIGN KEY (""WorkId"") REFERENCES ""Works"" (""Id"") ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ""IX_WorkTranslationReviewers_WorkId_Language_Status"" ON ""WorkTranslationReviewers"" (""WorkId"", ""Language"", ""Status"");

ALTER TABLE ""WorkChapterTranslations"" ADD COLUMN IF NOT EXISTS ""ValidatedAt"" timestamp with time zone NULL;
ALTER TABLE ""WorkChapterTranslations"" ADD COLUMN IF NOT EXISTS ""ValidatedByReviewerId"" uuid NULL;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_WorkChapterTranslations_WorkTranslationReviewers_ValidatedByReviewerId') THEN
        ALTER TABLE ""WorkChapterTranslations"" ADD CONSTRAINT ""FK_WorkChapterTranslations_WorkTranslationReviewers_ValidatedByReviewerId""
            FOREIGN KEY (""ValidatedByReviewerId"") REFERENCES ""WorkTranslationReviewers"" (""Id"") ON DELETE SET NULL;
    END IF;
END $$;
CREATE INDEX IF NOT EXISTS ""IX_WorkChapterTranslations_ValidatedByReviewerId"" ON ""WorkChapterTranslations"" (""ValidatedByReviewerId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
