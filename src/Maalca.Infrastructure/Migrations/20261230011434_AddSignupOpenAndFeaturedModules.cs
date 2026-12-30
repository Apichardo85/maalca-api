using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSignupOpenAndFeaturedModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FeaturedModules",
                table: "BusinessTypeShowcases",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SignupOpen",
                table: "BusinessTypeShowcases",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Las filas que ya existen quedan como estaba el registro antes (la lista fija de OnboardingService):
            // Restaurant 0, Barber 1, Service 2, Retail 3, Creator 4, Community 7, Dealer 8.
            migrationBuilder.Sql(@"UPDATE ""BusinessTypeShowcases"" SET ""SignupOpen"" = TRUE WHERE ""BusinessType"" IN (0, 1, 2, 3, 4, 7, 8);");

            // Contenido inicial que nadie ha editado todavía (UpdatedBy = 'contenido-inicial'): módulos destacados
            // por tipo y el dolor de e-CF solo para RD. Lo que ya se editó en /ops/sitio no se toca.
            migrationBuilder.Sql(@"
UPDATE ""BusinessTypeShowcases"" SET ""FeaturedModules"" = CASE ""BusinessType""
    WHEN 0 THEN 'orders,station,board,reservations,pos,inventory'
    WHEN 1 THEN 'appointments,queue,staff,board,invoices'
    WHEN 2 THEN 'appointments,proposals,invoices,catalog,staff'
    WHEN 3 THEN 'catalog,orders,inventory,pos,shipping'
    WHEN 8 THEN 'vehicles,page,proposals,invoices,staff'
END
WHERE ""UpdatedBy"" = 'contenido-inicial' AND ""FeaturedModules"" IS NULL AND ""BusinessType"" IN (0, 1, 2, 3, 8);
UPDATE ""PlatformFeatures"" SET ""VisibleCountries"" = 'DO'
WHERE ""UpdatedBy"" = 'contenido-inicial' AND ""Group"" = 'Pain' AND ""TitleEs"" = 'Facturar con comprobante fiscal es manual' AND ""VisibleCountries"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeaturedModules",
                table: "BusinessTypeShowcases");

            migrationBuilder.DropColumn(
                name: "SignupOpen",
                table: "BusinessTypeShowcases");
        }
    }
}
