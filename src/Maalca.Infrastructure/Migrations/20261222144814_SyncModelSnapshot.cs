using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <summary>
    /// Pone AppDbContextModelSnapshot al día sin tocar la base. Las migraciones escritas a mano no lo actualizaban,
    /// así que cualquier "migrations add" volvía a generar 191 operaciones ya aplicadas. Se compararon una por una
    /// contra producción y staging el 2026-12-22, sin diferencias. Up() y Down() van vacíos a propósito.
    /// </summary>
    public partial class SyncModelSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
