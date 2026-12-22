using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Crea lo que el modelo declara y a producción y staging les falta (comparación del 2026-12-22). El snapshot ya lo
    /// daba por hecho, así que EF nunca lo habría generado:
    /// - IX_StoreCustomers_PriceListId: ninguna migración lo creó.
    /// - IX_AuditLogEntries_AffiliateId y las dos columnas de Stripe en Invoices: están en AddModifierGroups, que figura
    ///   como aplicada en las dos bases sin que estas operaciones hayan quedado.
    /// Es idempotente: en una base creada desde cero, donde casi todo ya existe, no cambia lo que está bien.
    /// </summary>
    public partial class AlignSchemaDrift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // varchar(255) -> text no reescribe la tabla ni toca los datos.
            migrationBuilder.Sql(@"
CREATE INDEX IF NOT EXISTS ""IX_StoreCustomers_PriceListId"" ON ""StoreCustomers"" (""PriceListId"");
CREATE INDEX IF NOT EXISTS ""IX_AuditLogEntries_AffiliateId"" ON ""AuditLogEntries"" (""AffiliateId"");
ALTER TABLE ""Invoices"" ALTER COLUMN ""StripeCheckoutSessionId"" TYPE text;
ALTER TABLE ""Invoices"" ALTER COLUMN ""StripePaymentIntentId"" TYPE text;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Vacío a propósito: el estado anterior no era el mismo en todas las bases y el modelo exige el de Up().
        }
    }
}
