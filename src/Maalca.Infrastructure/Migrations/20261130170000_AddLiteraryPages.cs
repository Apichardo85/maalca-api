using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Páginas literarias (autor y sello): LiteraryProfiles (foto, texto, fragmento; manifiesto y "publicar"),
    /// ImprintCollections (colecciones del sello) y en Works la llave a la colección (CollectionId) y el aviso de
    /// "próximamente" (Announce). Solo AGREGA: dos tablas, dos columnas (una que admite null y un bool con
    /// default false), índices y llaves foráneas. Escrita a mano e idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130170000_AddLiteraryPages")]
    public partial class AddLiteraryPages : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS ""ImprintCollections"" (
    ""Id"" uuid NOT NULL,
    ""ImprintId"" uuid NOT NULL,
    ""Name"" character varying(80) NOT NULL,
    ""NameEn"" character varying(80) NULL,
    ""Slug"" character varying(90) NOT NULL,
    ""Genre"" character varying(60) NULL,
    ""GenreEn"" character varying(60) NULL,
    ""Description"" character varying(600) NULL,
    ""DescriptionEn"" character varying(600) NULL,
    ""Color"" character varying(7) NOT NULL DEFAULT '#3A3740',
    ""SortOrder"" integer NOT NULL DEFAULT 0,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_ImprintCollections"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_ImprintCollections_Affiliates_ImprintId"" FOREIGN KEY (""ImprintId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ImprintCollections_ImprintId_Slug"" ON ""ImprintCollections"" (""ImprintId"", ""Slug"");
CREATE INDEX IF NOT EXISTS ""IX_ImprintCollections_ImprintId_SortOrder"" ON ""ImprintCollections"" (""ImprintId"", ""SortOrder"");

ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""CollectionId"" uuid NULL;
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""Announce"" boolean NOT NULL DEFAULT false;
CREATE INDEX IF NOT EXISTS ""IX_Works_CollectionId"" ON ""Works"" (""CollectionId"");
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_Works_ImprintCollections_CollectionId') THEN
        ALTER TABLE ""Works"" ADD CONSTRAINT ""FK_Works_ImprintCollections_CollectionId""
            FOREIGN KEY (""CollectionId"") REFERENCES ""ImprintCollections"" (""Id"") ON DELETE SET NULL;
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS ""LiteraryProfiles"" (
    ""Id"" uuid NOT NULL,
    ""AffiliateId"" uuid NOT NULL,
    ""PhotoUrl"" character varying(500) NULL,
    ""Bio"" character varying(4000) NULL,
    ""BioEn"" character varying(4000) NULL,
    ""FragmentText"" character varying(2000) NULL,
    ""FragmentTextEn"" character varying(2000) NULL,
    ""FragmentWorkId"" uuid NULL,
    ""Manifesto"" character varying(4000) NULL,
    ""ManifestoEn"" character varying(4000) NULL,
    ""SubmissionsText"" character varying(2000) NULL,
    ""SubmissionsTextEn"" character varying(2000) NULL,
    ""SubmissionsEmail"" character varying(254) NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    CONSTRAINT ""PK_LiteraryProfiles"" PRIMARY KEY (""Id""),
    CONSTRAINT ""FK_LiteraryProfiles_Affiliates_AffiliateId"" FOREIGN KEY (""AffiliateId"") REFERENCES ""Affiliates"" (""Id"") ON DELETE CASCADE,
    CONSTRAINT ""FK_LiteraryProfiles_Works_FragmentWorkId"" FOREIGN KEY (""FragmentWorkId"") REFERENCES ""Works"" (""Id"") ON DELETE SET NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_LiteraryProfiles_AffiliateId"" ON ""LiteraryProfiles"" (""AffiliateId"");
CREATE INDEX IF NOT EXISTS ""IX_LiteraryProfiles_FragmentWorkId"" ON ""LiteraryProfiles"" (""FragmentWorkId"");
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS ""LiteraryProfiles"";
ALTER TABLE ""Works"" DROP CONSTRAINT IF EXISTS ""FK_Works_ImprintCollections_CollectionId"";
DROP INDEX IF EXISTS ""IX_Works_CollectionId"";
ALTER TABLE ""Works"" DROP COLUMN IF EXISTS ""Announce"";
ALTER TABLE ""Works"" DROP COLUMN IF EXISTS ""CollectionId"";
DROP TABLE IF EXISTS ""ImprintCollections"";
");
        }
    }
}
