using Maalca.Application.Equipment;
using Maalca.Application.Inventory;
using Maalca.Application.Quality;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Equipos, E6: carga inicial de equipos por CSV, todo o nada, con clientes, sedes, rentas y último servicio.</summary>
public class EquipmentCsvImportTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private const string Tz = "America/Santo_Domingo";
    private static DateOnly Today => StockLedger.Today(Tz);

    private async Task<(Guid Aid, Guid ItemId, Guid CustomerId)> NewStoreAsync()
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Carga Equipos", Slug = $"eqcsv-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "DO", Currency = "USD", Timezone = Tz,
            ModulosActivos = "catalog,inventory,equipment", ModulosCortesia = "equipment",
        };
        var item = new InventoryItem { AffiliateId = a.Id, Name = "Monitor de signos", Barcode = "MON-01", Quantity = 0, UnitPrice = 900m, TrackStock = true, Status = "Active", WarrantyMonths = 12 };
        var customer = new Customer { AffiliateId = a.Id, Name = "Hospital Central", Rnc = "101-00000-1" };
        db.AddRange(a, item, customer);
        await db.SaveChangesAsync();
        var plan = await new QualityService(db).CreatePlanAsync(a.Id, new UpsertQualityPlanRequest("Preventivo 90", IntervalDays: 90), "test");
        await new EquipmentService(db).UpdateItemSettingsAsync(a.Id, item.Id, new ItemEquipmentSettingsRequest(12, true, plan.Id), "test");
        return (a.Id, item.Id, customer.Id);
    }

    private static string Csv(params string[] rows) =>
        "Producto;Serie;Propiedad;Cliente;RNC;Sede;Ubicación;Instalado;Último servicio;Tarifa;Ciclo;Depósito;Desde;Cobrado hasta\n" + string.Join("\n", rows);

    [DbFact]
    public async Task Import_loads_stock_sold_and_rented_units_all_or_nothing()
    {
        var (aid, itemId, customerId) = await NewStoreAsync();
        var installed = Today.AddDays(-60);
        var starts = Today.AddMonths(-3).AddDays(-5);
        var paid = starts.AddMonths(2).AddDays(-1);
        var csv = Csv(
            "MON-01;S-1;bodega;;;;;;;;;;;",
            $"MON-01;S-2;vendido;;101000001;Piso 3;Sala 2;{installed:yyyy-MM-dd};{installed.AddDays(30):yyyy-MM-dd};;;;;",
            $"Monitor de signos;S-3;rentado;Clínica Nueva;;Sede Este;;{starts:yyyy-MM-dd};;150;mensual;300;{starts:yyyy-MM-dd};{paid:yyyy-MM-dd}");
        await using var db = database.NewContext();
        var import = new EquipmentCsvImport(db, new InventoryUnitService(db));

        var noCreate = await import.RunAsync(aid, new ImportEquipmentCsvRequest(csv, Preview: true), "test");
        Assert.Contains(noCreate!.Errors, e => e.Contains("Clínica Nueva"));

        var preview = await import.RunAsync(aid, new ImportEquipmentCsvRequest(csv, Preview: true, CreateMissingCustomers: true), "test");
        Assert.Empty(preview!.Errors);
        Assert.Equal(new[] { "Clínica Nueva" }, preview.NewCustomers);
        Assert.Equal(2, preview.NewSites.Count);
        Assert.False(await db.Assets.AnyAsync(a => a.AffiliateId == aid));

        var done = await import.RunAsync(aid, new ImportEquipmentCsvRequest(csv, Preview: false, CreateMissingCustomers: true), "test");
        Assert.Empty(done!.Errors);
        Assert.NotNull(done.ReceiptId);
        db.ChangeTracker.Clear();

        var units = await db.Assets.AsNoTracking().Where(a => a.AffiliateId == aid).ToDictionaryAsync(a => a.SerialNumber);
        Assert.Equal((AssetStatuses.InStock, AssetOwnerships.Own), (units["S-1"].Status, units["S-1"].Ownership));
        Assert.Equal((AssetStatuses.Sold, customerId, installed.AddMonths(12)), (units["S-2"].Status, units["S-2"].CustomerId!.Value, units["S-2"].WarrantyUntil!.Value));
        Assert.NotNull(units["S-2"].CustomerSiteId);
        Assert.Equal(AssetStatuses.Rented, units["S-3"].Status);
        Assert.Equal(1, (await db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == itemId)).Quantity);

        // Instalados: sin orden de instalación. Último servicio: próximo = +90 días.
        Assert.False(await db.WorkOrders.AnyAsync(w => w.AffiliateId == aid));
        var detail = await new EquipmentService(db).GetAsync(aid, units["S-2"].Id);
        Assert.Equal(installed.AddDays(120), detail!.Asset.NextServiceDue);

        // Renta: los dos meses cobrados fuera no salen en Por facturar; el tercero sí.
        var rental = await db.AssetRentals.AsNoTracking().Include(r => r.Charges).SingleAsync(r => r.AssetId == units["S-3"].Id);
        Assert.Equal(2, rental.Charges.Count);
        Assert.All(rental.Charges, c => Assert.Null(c.InvoiceId));
        var unbilled = await new RentalService(db).UnbilledAsync(aid);
        Assert.Equal(starts.AddMonths(2), Assert.Single(unbilled).PeriodStart);

        // Repetir el archivo falla entero: las series ya salieron.
        var again = await import.RunAsync(aid, new ImportEquipmentCsvRequest(csv, Preview: false, CreateMissingCustomers: true), "test");
        Assert.NotEmpty(again!.Errors);
        Assert.Null(again.ReceiptId);
        Assert.Equal(2, await db.Customers.CountAsync(c => c.AffiliateId == aid));
    }

    [DbFact]
    public async Task Bad_rows_write_nothing()
    {
        var (aid, _, _) = await NewStoreAsync();
        await using var db = database.NewContext();
        var import = new EquipmentCsvImport(db, new InventoryUnitService(db));
        var csv = Csv("MON-01;A-1;bodega;;;;;;;;;;;", "MON-01;A-1;bodega;;;;;;;;;;;", "NO-EXISTE;B-1;;;;;;;;;;;;", "MON-01;C-1;rentado;Hospital Central;;;;;;;;;;");
        var r = await import.RunAsync(aid, new ImportEquipmentCsvRequest(csv, Preview: false), "test");
        Assert.Equal(3, r!.Errors.Count);
        Assert.False(await db.Assets.AnyAsync(a => a.AffiliateId == aid));
    }
}
