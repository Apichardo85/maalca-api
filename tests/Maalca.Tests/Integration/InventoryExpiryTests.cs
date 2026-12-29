using System.Reflection;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Inventory;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Tests.Integration;

/// <summary>Inventario por unidad, F3: aviso diario de vencimientos, carga de lotes por CSV y datos demo de lotes.</summary>
public class InventoryExpiryTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    // 13:00 UTC = 8:00 en Nueva York (invierno): ya pasó la hora de envío.
    private static readonly DateTime Morning = new(2027, 1, 15, 13, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime BeforeSeven = new(2027, 1, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(2027, 1, 15);

    private async Task<(Guid Aid, Guid ItemId)> NewStoreAsync(string? itemName = null, string mode = InventoryTrackingModes.Lot,
        decimal quantity = 0, string? barcode = null, string language = "es", string country = "DO")
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Brechen Ejemplo", Slug = $"b-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = country, Currency = "USD", Timezone = "America/New_York",
            Language = language,
        };
        var item = new InventoryItem
        {
            AffiliateId = a.Id, Name = itemName ?? "Jeringas 5 ml", Quantity = quantity, UnitPrice = 25m, TrackStock = true,
            IsPubliclyVisible = true, Status = "Active", Barcode = barcode,
        };
        db.AddRange(a, item);
        await db.SaveChangesAsync();
        if (mode != InventoryTrackingModes.None)
            await new InventoryUnitService(db).SetTrackingAsync(a.Id, item.Id, new TrackingRequest(mode), "test");
        return (a.Id, item.Id);
    }

    private async Task ReceiveAsync(Guid aid, Guid itemId, params (string Lot, int Days, decimal Qty)[] lots)
    {
        await using var db = database.NewContext();
        await new InventoryUnitService(db).CreateReceiptAsync(aid, new CreateReceiptRequest(
            lots.Select(l => new ReceiptLineRequest(itemId, l.Qty, 1m, l.Lot, Day.AddDays(l.Days))).ToList()), "test");
    }

    private async Task<(IReadOnlyList<ExpiryDigest> Sent, List<string> Types)> RunAsync(DateTime at, Guid onlyFor)
    {
        await using var db = database.NewContext();
        var recorder = DispatchProxy.Create<IOwnerNotificationService, RecordingProxy>();
        var sent = await new InventoryExpiryNotifier(db, recorder, null, null).ProcessAsync(at);
        var mine = sent.Where(d => d.AffiliateId == onlyFor).ToList();
        var types = ((RecordingProxy)(object)recorder).Calls.Where(c => c.Aid == onlyFor).Select(c => c.Type).ToList();
        return (mine, types);
    }

    [DbFact]
    public async Task Digest_goes_once_per_stage_and_waits_for_seven_local()
    {
        var (aid, itemId) = await NewStoreAsync();
        // 60 días de aviso por defecto: SOON entra, LEJOS no, VIEJO ya venció.
        await ReceiveAsync(aid, itemId, ("SOON", 30, 10m), ("LEJOS", 200, 10m), ("VIEJO", -1, 5m));

        var (early, _) = await RunAsync(BeforeSeven, aid);
        Assert.Empty(early);

        var (first, types) = await RunAsync(Morning, aid);
        var digest = Assert.Single(first);
        Assert.Equal(new[] { "VIEJO", "SOON" }, digest.Lines.Select(l => l.Name).ToArray());
        Assert.True(digest.Lines[0].Expired);
        Assert.Equal(30, digest.Lines[1].DaysToExpiry);
        Assert.Equal(new[] { "inventory_expiry" }, types);

        var (again, _) = await RunAsync(Morning.AddHours(1), aid);
        Assert.Empty(again);

        // 31 días después SOON vence: segunda etapa, un solo aviso más.
        var (later, _) = await RunAsync(Morning.AddDays(31), aid);
        Assert.Equal("SOON", Assert.Single(Assert.Single(later).Lines).Name);
        await using var db = database.NewContext();
        Assert.All(await db.InventoryLots.Where(l => l.InventoryItemId == itemId && l.LotNumber != "LEJOS").ToListAsync(),
            l => Assert.Equal((short)2, l.AlertStage));
    }

    [DbFact]
    public async Task Per_product_days_documents_recalled_empty_and_demo()
    {
        var (aid, itemId) = await NewStoreAsync();
        await using (var db = database.NewContext())
        {
            var item = await db.InventoryItems.SingleAsync(i => i.Id == itemId);
            item.ExpiryAlertDays = 10;
            db.ProductDocuments.Add(new ProductDocument { AffiliateId = aid, InventoryItemId = itemId, Kind = "sanitary_registration", Name = "Registro DIGEMAPS", Url = "https://x/r.pdf", ExpiresAt = Day.AddDays(20) });
            db.ProductDocuments.Add(new ProductDocument { AffiliateId = aid, InventoryItemId = itemId, Name = "Demo", Url = "https://x/d.pdf", ExpiresAt = Day.AddDays(5), IsDemo = true });
            await db.SaveChangesAsync();
        }
        await ReceiveAsync(aid, itemId, ("DIAS30", 30, 10m), ("DIAS5", 5, 10m), ("RETIRADO", 3, 10m), ("VACIO", 2, 10m));
        await using (var db = database.NewContext())
        {
            var units = new InventoryUnitService(db);
            var lots = await db.InventoryLots.Where(l => l.InventoryItemId == itemId).ToDictionaryAsync(l => l.LotNumber);
            await units.UpdateLotAsync(aid, lots["RETIRADO"].Id, new UpdateLotRequest(Status: InventoryLotStatuses.Recalled), "test");
            await units.AdjustLotAsync(aid, lots["VACIO"].Id, new AdjustLotRequest(0));
        }

        var (sent, _) = await RunAsync(Morning, aid);
        // El producto avisa a 10 días (DIAS30 queda fuera); el documento usa los 60 del negocio; demo, retirado y vacío no.
        Assert.Equal(new[] { "DIAS5", "Registro DIGEMAPS" }, Assert.Single(sent).Lines.Select(l => l.Name).ToArray());
        Assert.Equal("document", Assert.Single(sent).Lines[1].Kind);
    }

    [DbFact]
    public async Task Correcting_expiry_resets_the_alert()
    {
        var (aid, itemId) = await NewStoreAsync();
        await ReceiveAsync(aid, itemId, ("L1", 10, 10m));
        Assert.Single((await RunAsync(Morning, aid)).Sent);
        await using (var db = database.NewContext())
        {
            var lot = await db.InventoryLots.SingleAsync(l => l.InventoryItemId == itemId);
            await new InventoryUnitService(db).UpdateLotAsync(aid, lot.Id, new UpdateLotRequest(ExpiresAt: Day.AddDays(5), Reason: "Fecha mal digitada"), "test");
        }
        Assert.Single((await RunAsync(Morning.AddHours(1), aid)).Sent);
    }

    [Fact]
    public void Stage_rules()
    {
        Assert.Equal((short)0, InventoryExpiryNotifier.Stage(Day.AddDays(61), Day, 60));
        Assert.Equal((short)1, InventoryExpiryNotifier.Stage(Day.AddDays(60), Day, 60));
        Assert.Equal((short)1, InventoryExpiryNotifier.Stage(Day, Day, 60));
        Assert.Equal((short)2, InventoryExpiryNotifier.Stage(Day.AddDays(-1), Day, 60));
        Assert.Equal((short)0, InventoryExpiryNotifier.Stage(Day, Day, 0));
    }

    // ── CSV con lote, vencimiento y serie ──

    private async Task<ReceiptCsvResultDto> ImportAsync(Guid aid, string csv, bool preview)
    {
        await using var db = database.NewContext();
        return (await new ReceiptCsvImport(db, new InventoryUnitService(db)).RunAsync(aid, new ImportReceiptCsvRequest(csv, preview, Reference: "Carga inicial"), "test"))!;
    }

    [DbFact]
    public async Task Csv_preview_writes_nothing_then_import_creates_one_receipt()
    {
        var (aid, itemId) = await NewStoreAsync(barcode: "7501234567890");
        var csv = "Código de barras;Lote;Vence;Cantidad;Costo\n" +
                  "7501234567890;A-1;31/03/2027;100;1,25\n" +
                  "Jeringas 5 ml;A-1;31/03/2027;50;1,25\n" +
                  "jeringas 5 ML;B-2;06/2027;20;1,40\n";

        var preview = await ImportAsync(aid, csv, preview: true);
        Assert.True(preview.Preview);
        Assert.Empty(preview.Errors);
        Assert.Equal(3, preview.Lines.Count);
        Assert.Equal(new DateOnly(2027, 6, 30), preview.Lines[2].ExpiresAt);
        await using (var db = database.NewContext())
            Assert.Equal(0, await db.InventoryLots.CountAsync(l => l.InventoryItemId == itemId));

        var done = await ImportAsync(aid, csv, preview: false);
        Assert.NotNull(done.ReceiptId);
        await using (var db = database.NewContext())
        {
            var lots = await db.InventoryLots.Where(l => l.InventoryItemId == itemId).ToDictionaryAsync(l => l.LotNumber);
            Assert.Equal(150m, lots["A-1"].QuantityOnHand);
            Assert.Equal(new DateOnly(2027, 3, 31), lots["A-1"].ExpiresAt);
            Assert.Equal(20m, lots["B-2"].QuantityOnHand);
            Assert.Equal(170m, (await db.InventoryItems.SingleAsync(i => i.Id == itemId)).Quantity);
            var receipt = await db.InventoryReceipts.Include(r => r.Lines).SingleAsync(r => r.Id == done.ReceiptId);
            Assert.Equal("Carga inicial", receipt.Reference);
            Assert.Equal(2, receipt.Lines.Count);
        }
    }

    [DbFact]
    public async Task Csv_is_all_or_nothing_and_reports_every_bad_row()
    {
        var (aid, itemId) = await NewStoreAsync();
        var (_, untracked) = await NewStoreAsync("Guantes", InventoryTrackingModes.None, 40m);
        var csv = "Producto,Lote,Vence,Cantidad\n" +
                  "Jeringas 5 ml,L1,2027-05-01,10\n" +
                  "No existe,L1,2027-05-01,10\n" +
                  "Jeringas 5 ml,,2027-05-01,10\n" +
                  "Jeringas 5 ml,L2,2027-13-45,10\n" +
                  "Jeringas 5 ml,L1,2027-06-01,5\n";
        var result = await ImportAsync(aid, csv, preview: false);
        Assert.Null(result.ReceiptId);
        Assert.Contains(result.Errors, e => e.Contains("No existe"));
        Assert.Contains(result.Errors, e => e.Contains("falta el lote"));
        Assert.Contains(result.Errors, e => e.Contains("no entiendo la fecha"));
        Assert.Contains(result.Errors, e => e.Contains("vencimientos distintos"));
        await using var db = database.NewContext();
        Assert.Equal(0, await db.InventoryLots.CountAsync(l => l.InventoryItemId == itemId));
        Assert.NotEqual(Guid.Empty, untracked);
    }

    [DbFact]
    public async Task Csv_switches_untracked_zero_stock_and_refuses_counted_stock()
    {
        var (aid, zeroId) = await NewStoreAsync("Monitor de signos", InventoryTrackingModes.None, 0m);
        await using (var db = database.NewContext())
        {
            db.InventoryItems.Add(new InventoryItem { AffiliateId = aid, Name = "Guantes", Quantity = 40, UnitPrice = 5, Status = "Active" });
            await db.SaveChangesAsync();
        }

        var refused = await ImportAsync(aid, "Producto,Lote,Cantidad\nGuantes,G1,10\n", preview: false);
        Assert.Contains(refused.Errors, e => e.Contains("Actívale el rastreo"));

        var ok = await ImportAsync(aid, "Producto,Serie\nMonitor de signos,SN-001\nMonitor de signos,SN-002\n", preview: false);
        Assert.Empty(ok.Errors);
        Assert.Equal(new[] { "Monitor de signos" }, ok.SwitchedToTracking);
        await using var check = database.NewContext();
        var item = await check.InventoryItems.SingleAsync(i => i.Id == zeroId);
        Assert.Equal(InventoryTrackingModes.Serial, item.TrackingMode);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(2, await check.Assets.CountAsync(x => x.InventoryItemId == zeroId && x.Status == AssetStatuses.InStock));

        var dup = await ImportAsync(aid, "Producto,Serie\nMonitor de signos,SN-003\nMonitor de signos,sn-003\n", preview: true);
        Assert.Contains(dup.Errors, e => e.Contains("repetida"));
    }

    [Fact]
    public void Csv_dates_follow_the_business_locale()
    {
        Assert.Equal(new DateOnly(2027, 3, 4), ReceiptCsvImport.ParseDate("04/03/2027", monthFirst: false, endOfMonth: true));
        Assert.Equal(new DateOnly(2027, 4, 3), ReceiptCsvImport.ParseDate("04/03/2027", monthFirst: true, endOfMonth: true));
        Assert.Equal(new DateOnly(2027, 2, 28), ReceiptCsvImport.ParseDate("02/2027", monthFirst: false, endOfMonth: true));
        Assert.Equal(new DateOnly(2027, 2, 1), ReceiptCsvImport.ParseDate("2027-02", monthFirst: false, endOfMonth: false));
        Assert.Equal(new DateOnly(2027, 12, 31), ReceiptCsvImport.ParseDate("2027-12-31", monthFirst: true, endOfMonth: true));
        Assert.Null(ReceiptCsvImport.ParseDate("31/31/2027", monthFirst: false, endOfMonth: true));
    }

    // ── Datos demo ──

    [DbFact]
    public async Task Retail_demo_has_lots_and_deleting_the_demo_item_removes_them()
    {
        Guid aid;
        await using (var db = database.NewContext())
        {
            var a = new Affiliate { Id = Guid.NewGuid(), Name = "Demo", Slug = $"d-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail, IsActive = true, Settings = "{}", Currency = "USD" };
            db.Affiliates.Add(a);
            await db.SaveChangesAsync();
            aid = a.Id;
            var onboarding = new OnboardingService(db, null!, null!, null!);
            typeof(OnboardingService).GetMethod("SeedDemoCatalog", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(onboarding, new object?[] { aid, BusinessType.Retail, "USD", "America/New_York" });
            await db.SaveChangesAsync();
        }

        Guid demoItemId;
        await using (var db = database.NewContext())
        {
            var lots = await db.InventoryLots.Where(l => l.AffiliateId == aid).OrderBy(l => l.LotNumber).ToListAsync();
            Assert.Equal(new[] { "DEMO-A", "DEMO-B" }, lots.Select(l => l.LotNumber).ToArray());
            Assert.All(lots, l => Assert.True(l.IsDemo));
            demoItemId = lots[0].InventoryItemId;
            var item = await db.InventoryItems.SingleAsync(i => i.Id == demoItemId);
            Assert.Equal(InventoryTrackingModes.Lot, item.TrackingMode);
            Assert.Equal(36m, item.Quantity);
            var expiring = await new InventoryUnitService(db).ExpiringAsync(aid, 60);
            Assert.Equal("DEMO-A", Assert.Single(expiring).LotNumber);
        }

        // El aviso diario no toma lo de ejemplo.
        Assert.Empty((await RunAsync(DateTime.UtcNow.Date.AddHours(20), aid)).Sent);

        await using (var db = database.NewContext())
            Assert.True(await new InventoryService(db, null!).DeleteInventoryItemAsync(aid, demoItemId));
        await using (var db = database.NewContext())
        {
            Assert.False(await db.InventoryItems.AnyAsync(i => i.Id == demoItemId));
            Assert.Equal(0, await db.InventoryLots.CountAsync(l => l.AffiliateId == aid));
            Assert.Equal(0, await db.InventoryReceipts.CountAsync(r => r.AffiliateId == aid));
            Assert.Equal(0, await db.InventoryMovements.CountAsync(m => m.InventoryItemId == demoItemId));
        }
    }

    public class RecordingProxy : DispatchProxy
    {
        public List<(Guid Aid, string Type)> Calls { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IOwnerNotificationService.NotifyAsync) && args is not null)
                Calls.Add(((Guid)args[0]!, (string)args[1]!));
            return targetMethod?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
        }
    }
}
