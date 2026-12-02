using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>Metadatos de tienda de la obra (idioma, palabras clave, BISAC, descripción, biografía). Solo agrega columnas que admiten null.</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202010000_AddWorkStoreMetadata")]
    public partial class AddWorkStoreMetadata : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""Language"" character varying(5) NULL;
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""Keywords"" character varying(800) NULL;
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""BisacCodes"" character varying(40) NULL;
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""StoreDescription"" character varying(4000) NULL;
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""StoreDescriptionEn"" character varying(4000) NULL;
ALTER TABLE ""Works"" ADD COLUMN IF NOT EXISTS ""AuthorBio"" character varying(2000) NULL;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
