using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Exoneración de cobro (ver BillingExemptReason): tres columnas nullable en Affiliates. Null para todos, así que
    /// ningún negocio cambia hasta que el admin lo exonere desde /ops. Idempotente.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261208193000_AddBillingExemption")]
    public partial class AddBillingExemption : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""BillingExemptReason"" character varying(20) NULL;
ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""BillingExemptAt"" timestamp with time zone NULL;
ALTER TABLE ""Affiliates"" ADD COLUMN IF NOT EXISTS ""BillingExemptNote"" character varying(300) NULL;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
