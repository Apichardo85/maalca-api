using Maalca.Application.Inventory;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Equipment;

public record ImportEquipmentCsvRequest(string CsvContent, bool Preview = true, bool CreateMissingCustomers = false, string? Reference = null);
public record EquipmentCsvLineDto(int Row, Guid InventoryItemId, string ItemName, string Serial, string Ownership, bool NewUnit,
    Guid? CustomerId, string? CustomerName, bool NewCustomer, string? SiteName, bool NewSite, string? LocationNote,
    DateOnly? InstalledAt, DateOnly? WarrantyUntil, DateOnly? LastService, decimal? Rate, string? Cycle, decimal? Deposit,
    DateOnly? RentalStartsOn, DateOnly? PaidThrough);
public record EquipmentCsvResultDto(bool Preview, int Rows, IReadOnlyList<EquipmentCsvLineDto> Lines, IReadOnlyList<string> Errors,
    IReadOnlyList<string> NewCustomers, IReadOnlyList<string> NewSites, IReadOnlyList<string> SwitchedToSerial, Guid? ReceiptId);

/// <summary>
/// Carga inicial de equipos por CSV (Equipos E6): cada fila es un equipo con su serie, y opcionalmente de quién es, dónde
/// está, su garantía, su último servicio y su renta. Todo o nada, con vista previa, como el CSV de recepciones.
///
/// - Producto por código de barras, código interno o nombre exacto; nunca se crea.
/// - Serie nueva: entra por UNA recepción normal (se puede anular). Serie que ya existe en bodega: se usa tal cual.
///   Serie que ya salió: error.
/// - Cliente por RNC/cédula y, si no, por nombre exacto; un nombre que coincide con dos clientes es error. Con
///   CreateMissingCustomers se crea el que no exista. La sede se busca por nombre dentro de ese cliente y se crea si falta.
///   El texto solo sirve para encontrar la fila una vez: lo que se guarda son llaves.
/// - Vendido: queda a nombre del cliente, sin orden de instalación si trae fecha de instalado.
/// - Rentado: renta activa desde la fecha dada; los periodos hasta "cobrado hasta" quedan como cobrados fuera de MaalCa
///   (sin factura), para que Por facturar no traiga meses viejos.
/// - Último servicio: una inspección aprobada con el plan del equipo, para que el próximo servicio salga bien.
/// </summary>
public class EquipmentCsvImport(AppDbContext db, InventoryUnitService units)
{
    public const int MaxRows = 2000;

    private sealed record Row(int N, Guid ItemId, string ItemName, string Serial, string Ownership, Guid? ExistingAssetId,
        Guid? CustomerId, string? CustomerKey, string? CustomerName, string? CustomerRnc, string? SiteName, string? SiteAddress,
        string? Location, DateOnly? Installed, DateOnly? Warranty, DateOnly? LastService, decimal? Rate, string? Cycle,
        decimal? Deposit, DateOnly? Starts, DateOnly? PaidThrough, decimal Cost);

    public async Task<EquipmentCsvResultDto?> RunAsync(Guid affiliateId, ImportEquipmentCsvRequest r, string? actor)
    {
        var affiliate = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId)
            .Select(a => new { a.Language, a.Country, a.Timezone }).FirstOrDefaultAsync();
        if (affiliate is null) return null;
        var monthFirst = affiliate.Language == "en" && (affiliate.Country is null or "US" or "USA");
        var today = StockLedger.Today(affiliate.Timezone);

        var lines = (r.CsvContent ?? "").Replace("\r\n", "\n").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count < 2) throw new InventoryRuleException("El archivo necesita una fila de títulos y al menos una fila de datos.");
        if (lines.Count - 1 > MaxRows) throw new InventoryRuleException($"Máximo {MaxRows} filas por archivo.");
        var sep = lines[0].Count(c => c == ';') > lines[0].Count(c => c == ',') ? ';' : ',';
        var map = MapHeaders(ReceiptCsvImport.ParseLine(lines[0], sep));
        if (!map.ContainsKey("product")) throw new InventoryRuleException("Falta la columna del producto (Producto, Código de barras o Código).");
        if (!map.ContainsKey("serial")) throw new InventoryRuleException("Falta la columna de la serie.");

        var items = await db.InventoryItems.AsNoTracking().Where(i => i.AffiliateId == affiliateId && i.Status != "Archived")
            .Select(i => new { i.Id, i.Name, i.Barcode, i.InternalCode, i.TrackingMode, i.Quantity, i.WarrantyMonths, i.RequiresInstallation, i.DefaultQualityPlanId })
            .ToListAsync();
        var byCode = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, Guid>();
        foreach (var i in items)
        {
            if (!string.IsNullOrWhiteSpace(i.Barcode)) byCode.TryAdd(i.Barcode.Trim(), i.Id);
            if (!string.IsNullOrWhiteSpace(i.InternalCode)) byCode.TryAdd(i.InternalCode.Trim(), i.Id);
            byName.TryAdd(ReceiptCsvImport.Normalize(i.Name), i.Id);
        }
        var itemsById = items.ToDictionary(i => i.Id);

        var customers = await db.Customers.AsNoTracking().Where(c => c.AffiliateId == affiliateId)
            .Select(c => new { c.Id, c.Name, c.Rnc }).ToListAsync();
        var byRnc = customers.Where(c => !string.IsNullOrWhiteSpace(c.Rnc)).GroupBy(c => Digits(c.Rnc!)).ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToList());
        var byCustomerName = customers.GroupBy(c => ReceiptCsvImport.Normalize(c.Name)).ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToList());
        var customerNames = customers.ToDictionary(c => c.Id, c => c.Name);
        var sites = await db.CustomerSites.AsNoTracking().Where(s => s.AffiliateId == affiliateId)
            .Select(s => new { s.Id, s.CustomerId, s.Name }).ToListAsync();
        var siteKey = sites.ToDictionary(s => (s.CustomerId, ReceiptCsvImport.Normalize(s.Name)), s => s.Id);

        var assets = await db.Assets.AsNoTracking().Where(a => a.AffiliateId == affiliateId)
            .Select(a => new { a.Id, a.InventoryItemId, a.SerialNumber, a.Status, a.Ownership }).ToListAsync();
        var assetByKey = assets.GroupBy(a => (a.InventoryItemId, a.SerialNumber.ToUpperInvariant())).ToDictionary(g => g.Key, g => g.First());

        var errors = new List<string>();
        var rows = new List<Row>();
        var seen = new HashSet<(Guid, string)>();
        var switchTo = new HashSet<Guid>();
        var newCustomers = new Dictionary<string, string>();
        var newSites = new HashSet<string>();

        for (var li = 1; li < lines.Count; li++)
        {
            var n = li + 1;
            var cols = ReceiptCsvImport.ParseLine(lines[li], sep);
            string? Cell(string f) => map.TryGetValue(f, out var idx) && idx < cols.Count && !string.IsNullOrWhiteSpace(cols[idx]) ? cols[idx].Trim() : null;
            DateOnly? Date(string f, out bool bad)
            {
                bad = false;
                var v = Cell(f);
                if (v is null) return null;
                var d = ReceiptCsvImport.ParseDate(v, monthFirst, endOfMonth: false);
                bad = d is null;
                return d;
            }

            var key = Cell("product");
            var serial = Cell("serial");
            if (key is null || serial is null) { errors.Add($"Fila {n}: faltan el producto o la serie."); continue; }
            if (serial.Length > 100) { errors.Add($"Fila {n}: la serie pasa de 100 caracteres."); continue; }
            if (!byCode.TryGetValue(key, out var itemId) && !byName.TryGetValue(ReceiptCsvImport.Normalize(key), out itemId))
            { errors.Add($"Fila {n}: no encontré \"{key}\" en el catálogo (búscalo por código de barras, código o nombre exacto)."); continue; }
            var item = itemsById[itemId];
            if (item.TrackingMode == InventoryTrackingModes.Lot) { errors.Add($"Fila {n}: \"{item.Name}\" se lleva por lote, no por serie."); continue; }
            if (item.TrackingMode == InventoryTrackingModes.None)
            {
                if (item.Quantity > 0)
                { errors.Add($"Fila {n}: \"{item.Name}\" tiene {item.Quantity:0.###} en existencia sin rastreo. Actívale el rastreo por serie en su ficha antes de cargar."); continue; }
                switchTo.Add(itemId);
            }
            if (!seen.Add((itemId, serial.ToUpperInvariant()))) { errors.Add($"Fila {n}: la serie {serial} está repetida en el archivo."); continue; }
            Guid? existing = null;
            if (assetByKey.TryGetValue((itemId, serial.ToUpperInvariant()), out var a))
            {
                if (a.Status != AssetStatuses.InStock || a.Ownership != AssetOwnerships.Own)
                { errors.Add($"Fila {n}: la serie {serial} de \"{item.Name}\" ya existe y no está en bodega."); continue; }
                existing = a.Id;
            }

            var customerCell = Cell("customer");
            var rncCell = Cell("rnc");
            var ownership = OwnershipFrom(Cell("ownership"), customerCell is not null || rncCell is not null);
            if (ownership is null) { errors.Add($"Fila {n}: propiedad \"{Cell("ownership")}\" no se entiende; usa bodega, vendido o rentado."); continue; }

            Guid? customerId = null;
            string? customerName = null, customerKey = null;
            if (ownership != AssetOwnerships.Own)
            {
                if (customerCell is null && rncCell is null) { errors.Add($"Fila {n}: un equipo vendido o rentado necesita el cliente."); continue; }
                if (rncCell is not null && byRnc.TryGetValue(Digits(rncCell), out var byTax))
                {
                    if (byTax.Count > 1) { errors.Add($"Fila {n}: el RNC {rncCell} está en {byTax.Count} clientes; deja uno solo."); continue; }
                    customerId = byTax[0];
                }
                else if (customerCell is not null && byCustomerName.TryGetValue(ReceiptCsvImport.Normalize(customerCell), out var byN))
                {
                    if (byN.Count > 1) { errors.Add($"Fila {n}: hay {byN.Count} clientes llamados \"{customerCell}\"; agrega su RNC para saber cuál es."); continue; }
                    customerId = byN[0];
                }
                if (customerId is { } cid) customerName = customerNames[cid];
                else
                {
                    if (customerCell is null) { errors.Add($"Fila {n}: ningún cliente tiene el RNC {rncCell}; agrega el nombre para crearlo."); continue; }
                    if (!r.CreateMissingCustomers) { errors.Add($"Fila {n}: no encontré el cliente \"{customerCell}\". Créalo antes o marca crear los clientes que falten."); continue; }
                    customerKey = rncCell is not null ? "rnc:" + Digits(rncCell) : "name:" + ReceiptCsvImport.Normalize(customerCell);
                    customerName = customerCell;
                    newCustomers.TryAdd(customerKey, customerCell);
                }
            }

            var siteName = ownership == AssetOwnerships.Own ? null : Cell("site");
            if (siteName is not null)
            {
                var exists = customerId is { } c && siteKey.ContainsKey((c, ReceiptCsvImport.Normalize(siteName)));
                if (!exists) newSites.Add($"{customerName} · {siteName}");
            }

            var installed = Date("installed", out var badI);
            var warranty = Date("warranty", out var badW);
            var last = Date("lastservice", out var badL);
            var starts = Date("rentalstart", out var badS);
            var paid = Date("paidthrough", out var badP);
            if (badI || badW || badL || badS || badP) { errors.Add($"Fila {n}: hay una fecha que no entiendo (usa aaaa-mm-dd)."); continue; }
            if (installed > today || last > today) { errors.Add($"Fila {n}: la instalación o el último servicio están en el futuro."); continue; }
            if (last is not null && (item.DefaultQualityPlanId is null))
            { errors.Add($"Fila {n}: \"{item.Name}\" no tiene plan de Calidad por defecto; ponle uno en su ficha para registrar el último servicio."); continue; }
            if (ownership == AssetOwnerships.Own && (installed is not null || warranty is not null))
            { errors.Add($"Fila {n}: un equipo en bodega no lleva instalación ni garantía."); continue; }
            if (ownership == AssetOwnerships.Customer && warranty is null && item.WarrantyMonths is { } months)
                warranty = (installed ?? today).AddMonths(months);

            decimal? rate = null, deposit = null;
            string? cycle = null;
            if (ownership == AssetOwnerships.Rented)
            {
                rate = ReceiptCsvImport.Number(Cell("rate"));
                if (rate is not > 0) { errors.Add($"Fila {n}: un equipo rentado necesita la tarifa, mayor que 0."); continue; }
                cycle = CycleFrom(Cell("cycle"));
                if (cycle is null) { errors.Add($"Fila {n}: ciclo \"{Cell("cycle")}\" no se entiende; usa mensual o semanal."); continue; }
                deposit = ReceiptCsvImport.Number(Cell("deposit")) ?? 0m;
                if (deposit < 0) { errors.Add($"Fila {n}: el depósito no puede ser negativo."); continue; }
                starts ??= installed;
                if (starts is null) { errors.Add($"Fila {n}: un equipo rentado necesita la fecha de inicio de la renta."); continue; }
                if (starts > today) { errors.Add($"Fila {n}: la renta empieza en el futuro; créala desde Rentas."); continue; }
                if (paid is not null && paid < starts) { errors.Add($"Fila {n}: cobrado hasta es antes del inicio de la renta."); continue; }
            }
            else if (Cell("rate") is not null) { errors.Add($"Fila {n}: la tarifa solo va en equipos rentados."); continue; }

            var cost = ReceiptCsvImport.Number(Cell("cost")) ?? 0m;
            if (cost < 0) { errors.Add($"Fila {n}: el costo no es un número válido."); continue; }

            rows.Add(new Row(n, itemId, item.Name, serial, ownership, existing, customerId, customerKey, customerName, rncCell, siteName,
                Cell("address"), Cell("location"), installed, warranty, last, rate, cycle, deposit, starts, paid, cost));
        }

        var switched = switchTo.Select(id => itemsById[id].Name).OrderBy(x => x).ToList();
        var dto = rows.Select(x => new EquipmentCsvLineDto(x.N, x.ItemId, x.ItemName, x.Serial, x.Ownership, x.ExistingAssetId is null,
            x.CustomerId, x.CustomerName, x.CustomerKey is not null, x.SiteName,
            x.SiteName is not null && !(x.CustomerId is { } c && siteKey.ContainsKey((c, ReceiptCsvImport.Normalize(x.SiteName)))),
            x.Location, x.Installed, x.Warranty, x.LastService, x.Rate, x.Cycle, x.Deposit, x.Starts, x.PaidThrough)).ToList();
        if (errors.Count > 0 || r.Preview || rows.Count == 0)
            return new EquipmentCsvResultDto(r.Preview || errors.Count > 0, lines.Count - 1, dto, errors,
                newCustomers.Values.OrderBy(x => x).ToList(), newSites.OrderBy(x => x).ToList(), switched, null);

        // ── Escritura: una transacción para todo ─────────────────────────────
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        try
        {
            var createdCustomers = new Dictionary<string, Guid>();
            foreach (var (k, name) in newCustomers)
            {
                var rnc = rows.First(x => x.CustomerKey == k).CustomerRnc;
                var c = new Customer { AffiliateId = affiliateId, Name = name.Length > 200 ? name[..200] : name, Rnc = rnc, Notes = "Creado por la carga de equipos (CSV)." };
                db.Customers.Add(c);
                createdCustomers[k] = c.Id;
            }
            await db.SaveChangesAsync();
            Guid CustomerOf(Row x) => x.CustomerId ?? createdCustomers[x.CustomerKey!];

            var siteIds = new Dictionary<(Guid, string), Guid>(siteKey);
            foreach (var x in rows.Where(x => x.SiteName is not null))
            {
                var k = (CustomerOf(x), ReceiptCsvImport.Normalize(x.SiteName!));
                if (siteIds.ContainsKey(k)) continue;
                var s = new CustomerSite { AffiliateId = affiliateId, CustomerId = k.Item1, Name = x.SiteName!, Address = x.SiteAddress };
                db.CustomerSites.Add(s);
                siteIds[k] = s.Id;
            }
            await db.SaveChangesAsync();

            foreach (var id in switchTo)
                await units.SetTrackingAsync(affiliateId, id, new TrackingRequest(InventoryTrackingModes.Serial), actor);

            Guid? receiptId = null;
            var fresh = rows.Where(x => x.ExistingAssetId is null).ToList();
            if (fresh.Count > 0)
            {
                var receiptLines = new List<ReceiptLineRequest>();
                foreach (var g in fresh.GroupBy(x => (x.ItemId, x.Cost)))
                {
                    var serials = g.Select(x => x.Serial).ToList();
                    for (var i = 0; i < serials.Count; i += InventoryUnitService.MaxSerialsPerLine)
                    {
                        var chunk = serials.Skip(i).Take(InventoryUnitService.MaxSerialsPerLine).ToList();
                        receiptLines.Add(new ReceiptLineRequest(g.Key.ItemId, chunk.Count, g.Key.Cost, Serials: chunk));
                    }
                }
                if (receiptLines.Count > InventoryUnitService.MaxLinesPerReceipt)
                    throw new InventoryRuleException($"El archivo da {receiptLines.Count} líneas de recepción; el máximo es {InventoryUnitService.MaxLinesPerReceipt}. Divídelo en dos.");
                var receipt = await units.CreateReceiptAsync(affiliateId, new CreateReceiptRequest(receiptLines, null, null,
                    string.IsNullOrWhiteSpace(r.Reference) ? "Carga de equipos por CSV" : r.Reference, $"Importada de un archivo de {rows.Count} equipos."), actor);
                receiptId = receipt.Id;
            }

            var itemIds = rows.Select(x => x.ItemId).Distinct().ToList();
            var tracked = await db.InventoryItems.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
            var allAssets = await db.Assets.Where(a => a.AffiliateId == affiliateId && itemIds.Contains(a.InventoryItemId)).ToListAsync();
            var assetFor = allAssets.GroupBy(a => (a.InventoryItemId, a.SerialNumber.ToUpperInvariant())).ToDictionary(g => g.Key, g => g.First());

            foreach (var x in rows)
            {
                var item = tracked[x.ItemId];
                var asset = assetFor[(x.ItemId, x.Serial.ToUpperInvariant())];
                if (x.Ownership == AssetOwnerships.Own) continue;
                var customerId = CustomerOf(x);
                Guid? siteId = x.SiteName is null ? null : siteIds[(customerId, ReceiptCsvImport.Normalize(x.SiteName))];

                asset.CustomerId = customerId;
                asset.CustomerSiteId = siteId;
                asset.LocationNote = x.Location;
                asset.InstalledAt = x.Installed;
                asset.UpdatedAt = DateTime.UtcNow;
                item.Quantity = Math.Max(0, item.Quantity - 1);

                Guid? rentalId = null;
                if (x.Ownership == AssetOwnerships.Customer)
                {
                    asset.Status = AssetStatuses.Sold;
                    asset.Ownership = AssetOwnerships.Customer;
                    asset.WarrantyUntil = x.Warranty;
                    var m = StockLedger.Record(db, item, "out", 1, StockSource.Adjustment(), "Carga inicial de equipos: ya estaba vendido");
                    m.AssetId = asset.Id;
                    db.AssetEvents.Add(new AssetEvent { AffiliateId = affiliateId, AssetId = asset.Id, Type = AssetEventTypes.Sold, CustomerId = customerId, CustomerSiteId = siteId, Notes = "Carga inicial por CSV", CreatedBy = actor });
                }
                else
                {
                    var rental = new AssetRental
                    {
                        AffiliateId = affiliateId, AssetId = asset.Id, CustomerId = customerId, CustomerSiteId = siteId, StartsOn = x.Starts!.Value,
                        Rate = x.Rate!.Value, Cycle = x.Cycle!, Deposit = x.Deposit ?? 0m, Notes = "Carga inicial por CSV",
                    };
                    db.AssetRentals.Add(rental);
                    rentalId = rental.Id;
                    if (x.PaidThrough is { } paid)
                        foreach (var p in RentalService.Pending(rental, paid.AddDays(1)).Where(p => p.End <= paid))
                            db.AssetRentalCharges.Add(new AssetRentalCharge { AssetRentalId = rental.Id, PeriodStart = p.Start, PeriodEnd = p.End, Amount = p.Amount, Prorated = p.Prorated });
                    asset.Status = AssetStatuses.Rented;
                    asset.Ownership = AssetOwnerships.Rented;
                    var m = StockLedger.Record(db, item, "out", 1, StockSource.Rental(rental.Id, customerId), "Carga inicial de equipos: ya estaba rentado");
                    m.AssetId = asset.Id;
                    db.AssetEvents.Add(new AssetEvent { AffiliateId = affiliateId, AssetId = asset.Id, Type = AssetEventTypes.Rented, CustomerId = customerId, CustomerSiteId = siteId, AssetRentalId = rental.Id, Notes = "Carga inicial por CSV", CreatedBy = actor });
                }
                if (x.Installed is not null)
                    db.AssetEvents.Add(new AssetEvent { AffiliateId = affiliateId, AssetId = asset.Id, Type = AssetEventTypes.Installed, CustomerId = customerId, CustomerSiteId = siteId, OccurredAt = x.Installed.Value.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc), CreatedBy = actor });
                else if (item.RequiresInstallation)
                    db.WorkOrders.Add(new WorkOrder
                    {
                        AffiliateId = affiliateId, Type = WorkOrderTypes.Installation, Status = WorkOrderStatuses.Unassigned, AssetId = asset.Id,
                        CustomerId = customerId, CustomerSiteId = siteId, AssetRentalId = rentalId,
                        Title = $"Instalar {item.Name} · {asset.SerialNumber}", CreatedBy = "system",
                    });
                if (x.LastService is { } last)
                    db.QualityInspections.Add(new QualityInspection
                    {
                        AffiliateId = affiliateId, QualityPlanId = asset.QualityPlanId ?? item.DefaultQualityPlanId, AssetId = asset.Id, InspectedAt = last,
                        Result = QualityResults.Pass, Notes = "Último servicio según la carga inicial (CSV).", CreatedBy = actor,
                    });
            }
            await db.SaveChangesAsync();
            if (tx is not null) await tx.CommitAsync();

            return new EquipmentCsvResultDto(false, lines.Count - 1, dto, errors, newCustomers.Values.OrderBy(x => x).ToList(),
                newSites.OrderBy(x => x).ToList(), switched, receiptId);
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private static string? OwnershipFrom(string? v, bool hasCustomer)
    {
        if (v is null) return hasCustomer ? AssetOwnerships.Customer : AssetOwnerships.Own;
        return ReceiptCsvImport.NormalizeHeader(v) switch
        {
            "bodega" or "enbodega" or "propio" or "nuestro" or "own" or "stock" or "instock" => AssetOwnerships.Own,
            "vendido" or "venta" or "cliente" or "customer" or "sold" => AssetOwnerships.Customer,
            "rentado" or "renta" or "alquilado" or "rented" or "rental" => AssetOwnerships.Rented,
            _ => null,
        };
    }

    private static string? CycleFrom(string? v) => v is null ? AssetRentalCycles.Monthly : ReceiptCsvImport.NormalizeHeader(v) switch
    {
        "mensual" or "mes" or "monthly" or "month" => AssetRentalCycles.Monthly,
        "semanal" or "semana" or "weekly" or "week" => AssetRentalCycles.Weekly,
        _ => null,
    };

    private static string Digits(string v) => new(v.Where(char.IsLetterOrDigit).ToArray());

    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["product"] = ["producto", "product", "modelo", "model", "codigodebarras", "codigobarras", "barcode", "upc", "sku", "codigo", "code", "codigointerno"],
        ["serial"] = ["serie", "serial", "numerodeserie", "serialnumber", "sn", "nodeserie"],
        ["ownership"] = ["propiedad", "estado", "ownership", "status", "tipo"],
        ["customer"] = ["cliente", "customer", "nombredelcliente", "customername"],
        ["rnc"] = ["rnc", "cedula", "rnccedula", "taxid", "ein"],
        ["site"] = ["sede", "site", "sucursal", "branch"],
        ["address"] = ["direccion", "direcciondelasede", "address", "siteaddress"],
        ["location"] = ["ubicacion", "location", "area", "sala"],
        ["installed"] = ["instalado", "instalacion", "fechadeinstalacion", "installed", "installedat", "installedon"],
        ["warranty"] = ["garantia", "garantiahasta", "warranty", "warrantyuntil"],
        ["lastservice"] = ["ultimoservicio", "ultimopreventivo", "ultimomantenimiento", "lastservice", "lastmaintenance"],
        ["rate"] = ["tarifa", "renta", "montorenta", "rate", "rent"],
        ["cycle"] = ["ciclo", "cobro", "cycle", "billingcycle"],
        ["deposit"] = ["deposito", "deposit"],
        ["rentalstart"] = ["desde", "iniciorenta", "inicio", "rentadesde", "startson", "rentalstart", "start"],
        ["paidthrough"] = ["cobradohasta", "pagadohasta", "paidthrough", "billedthrough"],
        ["cost"] = ["costo", "cost", "unitcost", "costounitario"],
    };

    private static Dictionary<string, int> MapHeaders(List<string> headers)
    {
        var map = new Dictionary<string, int>();
        for (var h = 0; h < headers.Count; h++)
        {
            var key = ReceiptCsvImport.NormalizeHeader(headers[h]);
            foreach (var kv in Aliases)
                if (!map.ContainsKey(kv.Key) && kv.Value.Contains(key)) { map[kv.Key] = h; break; }
        }
        return map;
    }
}
