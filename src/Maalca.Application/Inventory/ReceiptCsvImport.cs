using System.Globalization;
using System.Text;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Inventory;

public record ImportReceiptCsvRequest(string CsvContent, bool Preview = true, Guid? SupplierId = null, string? Reference = null, DateTime? ReceivedAt = null);
public record ReceiptCsvLineDto(int Row, Guid InventoryItemId, string ItemName, string Mode, decimal Quantity, decimal UnitCost,
    string? LotNumber, DateOnly? ExpiresAt, DateOnly? ManufacturedAt, string? Serial);
public record ReceiptCsvResultDto(bool Preview, int Rows, IReadOnlyList<ReceiptCsvLineDto> Lines, IReadOnlyList<string> Errors,
    IReadOnlyList<string> SwitchedToTracking, Guid? ReceiptId);

/// <summary>
/// Carga de existencia por CSV con lote, vencimiento y serie: entra como UNA recepción normal (misma validación que
/// la pantalla, mismos movimientos, se puede anular). El catálogo se importa antes por el CSV de inventario: aquí
/// el producto se busca por código de barras, código interno o nombre, nunca se crea.
///
/// Todo o nada: con cualquier fila inválida no se escribe nada y se devuelven todos los errores. Un producto sin rastreo
/// y con existencia 0 pasa solo a "por lote" (o "por serie") porque no hay existencia que perder; con existencia > 0
/// se rechaza, para no sumar dos veces lo que ya estaba contado.
///
/// Fechas: aaaa-mm-dd siempre; con barras, dd/mm/aaaa, salvo negocios en inglés de EE. UU. (mm/dd/aaaa); "mm/aaaa"
/// o "aaaa-mm" (como viene en el empaque) = último día de ese mes.
/// </summary>
public class ReceiptCsvImport(AppDbContext db, InventoryUnitService units)
{
    public const int MaxRows = 2000;

    public async Task<ReceiptCsvResultDto?> RunAsync(Guid affiliateId, ImportReceiptCsvRequest r, string? actor)
    {
        var affiliate = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId)
            .Select(a => new { a.Language, a.Country }).FirstOrDefaultAsync();
        if (affiliate is null) return null;
        var monthFirst = affiliate.Language == "en" && (affiliate.Country is null or "US" or "USA");

        var lines = (r.CsvContent ?? "").Replace("\r\n", "\n").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count < 2) throw new InventoryRuleException("El archivo necesita una fila de títulos y al menos una fila de datos.");
        if (lines.Count - 1 > MaxRows) throw new InventoryRuleException($"Máximo {MaxRows} filas por archivo.");

        // Excel en español guarda con punto y coma: el separador sale de la fila de títulos.
        var sep = lines[0].Count(c => c == ';') > lines[0].Count(c => c == ',') ? ';' : ',';
        var map = MapHeaders(ParseLine(lines[0], sep));
        if (!map.ContainsKey("product"))
            throw new InventoryRuleException("Falta la columna del producto (Producto, Código de barras o Código).");

        var items = await db.InventoryItems.AsNoTracking()
            .Where(i => i.AffiliateId == affiliateId && i.Status != "Archived")
            .Select(i => new { i.Id, i.Name, i.Barcode, i.InternalCode, i.TrackingMode, i.Quantity })
            .ToListAsync();
        var byCode = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, Guid>();
        foreach (var i in items)
        {
            if (!string.IsNullOrWhiteSpace(i.Barcode)) byCode.TryAdd(i.Barcode.Trim(), i.Id);
            if (!string.IsNullOrWhiteSpace(i.InternalCode)) byCode.TryAdd(i.InternalCode.Trim(), i.Id);
            byName.TryAdd(Normalize(i.Name), i.Id);
        }
        var itemsById = items.ToDictionary(i => i.Id);

        var errors = new List<string>();
        var parsed = new List<ReceiptCsvLineDto>();
        var switchTo = new Dictionary<Guid, string>();
        var serialsSeen = new HashSet<(Guid, string)>(new SerialComparer());

        for (var li = 1; li < lines.Count; li++)
        {
            var row = li + 1;
            var cols = ParseLine(lines[li], sep);
            string? Cell(string f) => map.TryGetValue(f, out var idx) && idx < cols.Count && !string.IsNullOrWhiteSpace(cols[idx]) ? cols[idx].Trim() : null;

            var key = Cell("product");
            if (key is null) { errors.Add($"Fila {row}: falta el producto."); continue; }
            if (!byCode.TryGetValue(key, out var itemId) && !byName.TryGetValue(Normalize(key), out itemId))
            { errors.Add($"Fila {row}: no encontré \"{key}\" en el catálogo (búscalo por código de barras, código o nombre exacto)."); continue; }
            var item = itemsById[itemId];

            var lot = Cell("lot");
            var serial = Cell("serial");
            if (lot is not null && serial is not null) { errors.Add($"Fila {row}: un producto va por lote o por serie, no por los dos."); continue; }

            var mode = item.TrackingMode;
            var wanted = lot is not null ? InventoryTrackingModes.Lot : serial is not null ? InventoryTrackingModes.Serial : InventoryTrackingModes.None;
            if (mode == InventoryTrackingModes.None && wanted != InventoryTrackingModes.None)
            {
                if (switchTo.TryGetValue(itemId, out var already) && already != wanted)
                { errors.Add($"Fila {row}: \"{item.Name}\" trae filas con lote y filas con serie."); continue; }
                if (item.Quantity > 0)
                {
                    errors.Add($"Fila {row}: \"{item.Name}\" tiene {item.Quantity:0.###} en existencia sin rastreo. Actívale el rastreo por " +
                               $"{(wanted == InventoryTrackingModes.Lot ? "lote" : "serie")} en su ficha antes de cargar, para no contar dos veces.");
                    continue;
                }
                switchTo[itemId] = wanted;
                mode = wanted;
            }
            if (mode == InventoryTrackingModes.Lot && lot is null) { errors.Add($"Fila {row}: \"{item.Name}\" se lleva por lote: falta el lote."); continue; }
            if (mode == InventoryTrackingModes.Serial && serial is null) { errors.Add($"Fila {row}: \"{item.Name}\" se lleva por serie: falta la serie."); continue; }
            if (mode == InventoryTrackingModes.None)
            { errors.Add($"Fila {row}: \"{item.Name}\" no se lleva por lote ni serie; su existencia se carga en el CSV de inventario."); continue; }
            if (mode == InventoryTrackingModes.Serial && lot is not null) { errors.Add($"Fila {row}: \"{item.Name}\" se lleva por serie, no por lote."); continue; }
            if (mode == InventoryTrackingModes.Lot && serial is not null) { errors.Add($"Fila {row}: \"{item.Name}\" se lleva por lote, no por serie."); continue; }

            var qtyCell = Cell("quantity");
            decimal qty;
            if (mode == InventoryTrackingModes.Serial)
            {
                qty = 1;
                if (qtyCell is not null && (Number(qtyCell) ?? 0) != 1) { errors.Add($"Fila {row}: cada serie es una unidad; deja la cantidad en 1 o vacía."); continue; }
                if (!serialsSeen.Add((itemId, serial!))) { errors.Add($"Fila {row}: la serie {serial} está repetida en el archivo."); continue; }
            }
            else
            {
                if (Number(qtyCell) is not decimal q || q <= 0) { errors.Add($"Fila {row}: la cantidad debe ser un número mayor que 0."); continue; }
                qty = q;
            }

            var costCell = Cell("cost");
            var cost = costCell is null ? 0m : Number(costCell) ?? -1m;
            if (cost < 0) { errors.Add($"Fila {row}: el costo no es un número válido."); continue; }

            DateOnly? expires = null, made = null;
            var expCell = Cell("expires");
            if (expCell is not null)
            {
                if (mode != InventoryTrackingModes.Lot) { errors.Add($"Fila {row}: el vencimiento va por lote."); continue; }
                expires = ParseDate(expCell, monthFirst, endOfMonth: true);
                if (expires is null) { errors.Add($"Fila {row}: no entiendo la fecha de vencimiento \"{expCell}\"."); continue; }
            }
            var madeCell = Cell("manufactured");
            if (madeCell is not null && mode == InventoryTrackingModes.Lot)
            {
                made = ParseDate(madeCell, monthFirst, endOfMonth: false);
                if (made is null) { errors.Add($"Fila {row}: no entiendo la fecha de fabricación \"{madeCell}\"."); continue; }
            }

            parsed.Add(new ReceiptCsvLineDto(row, itemId, item.Name, mode, qty, cost, lot, expires, made, serial));
        }

        // Un mismo lote repetido en el archivo se suma, pero solo si el vencimiento coincide.
        foreach (var g in parsed.Where(p => p.Mode == InventoryTrackingModes.Lot).GroupBy(p => (p.InventoryItemId, Lot: p.LotNumber!.ToUpperInvariant())))
            if (g.Select(p => p.ExpiresAt).Distinct().Count() > 1)
                errors.Add($"Filas {string.Join(", ", g.Select(p => p.Row))}: el lote {g.First().LotNumber} de \"{g.First().ItemName}\" trae vencimientos distintos.");

        var switched = switchTo.Keys.Select(id => itemsById[id].Name).OrderBy(n => n).ToList();
        if (errors.Count > 0 || r.Preview || parsed.Count == 0)
            return new ReceiptCsvResultDto(r.Preview || errors.Count > 0, lines.Count - 1, parsed, errors, switched, null);

        var request = new CreateReceiptRequest(
            BuildLines(parsed),
            r.SupplierId,
            r.ReceivedAt,
            string.IsNullOrWhiteSpace(r.Reference) ? "Carga por CSV" : r.Reference,
            $"Importada de un archivo de {parsed.Count} filas.");
        if (request.Lines.Count > InventoryUnitService.MaxLinesPerReceipt)
            throw new InventoryRuleException($"El archivo da {request.Lines.Count} líneas de recepción; el máximo es {InventoryUnitService.MaxLinesPerReceipt}. Divídelo en dos.");

        // Activar el rastreo (solo productos en 0) conserva sus días de aviso y retiro.
        foreach (var (id, mode) in switchTo)
        {
            var current = await db.InventoryItems.AsNoTracking().Where(i => i.Id == id).Select(i => new { i.ExpiryAlertDays, i.RemovalDays }).FirstAsync();
            await units.SetTrackingAsync(affiliateId, id, new TrackingRequest(mode, current.ExpiryAlertDays, current.RemovalDays), actor);
        }
        var receipt = await units.CreateReceiptAsync(affiliateId, request, actor);
        return new ReceiptCsvResultDto(false, lines.Count - 1, parsed, errors, switched, receipt.Id);
    }

    private static List<ReceiptLineRequest> BuildLines(List<ReceiptCsvLineDto> parsed)
    {
        var result = new List<ReceiptLineRequest>();
        foreach (var g in parsed.Where(p => p.Mode == InventoryTrackingModes.Lot)
                     .GroupBy(p => (p.InventoryItemId, Lot: p.LotNumber!.ToUpperInvariant(), p.UnitCost)))
        {
            var first = g.First();
            result.Add(new ReceiptLineRequest(first.InventoryItemId, g.Sum(p => p.Quantity), first.UnitCost, first.LotNumber,
                first.ExpiresAt, g.Select(p => p.ManufacturedAt).FirstOrDefault(d => d is not null)));
        }
        foreach (var g in parsed.Where(p => p.Mode == InventoryTrackingModes.Serial).GroupBy(p => (p.InventoryItemId, p.UnitCost)))
        {
            var serials = g.Select(p => p.Serial!).ToList();
            for (var i = 0; i < serials.Count; i += InventoryUnitService.MaxSerialsPerLine)
            {
                var chunk = serials.Skip(i).Take(InventoryUnitService.MaxSerialsPerLine).ToList();
                result.Add(new ReceiptLineRequest(g.Key.InventoryItemId, chunk.Count, g.Key.UnitCost, Serials: chunk));
            }
        }
        return result;
    }

    // ── Lectura del archivo ──────────────────────────────────────────────────

    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["product"] = ["producto", "product", "nombre", "name", "codigodebarras", "codigobarras", "barcode", "upc", "sku", "codigo", "code", "codigointerno"],
        ["lot"] = ["lote", "lot", "lotnumber", "numerodelote", "batch"],
        ["serial"] = ["serie", "serial", "numerodeserie", "serialnumber", "sn"],
        ["expires"] = ["vence", "vencimiento", "fechadevencimiento", "expira", "expires", "expiry", "expiration", "exp", "caducidad"],
        ["manufactured"] = ["fabricado", "fabricacion", "fechadefabricacion", "manufactured", "mfg", "elaboracion"],
        ["quantity"] = ["cantidad", "quantity", "qty", "unidades", "existencia"],
        ["cost"] = ["costo", "cost", "unitcost", "costounitario"],
    };

    private static Dictionary<string, int> MapHeaders(List<string> headers)
    {
        var map = new Dictionary<string, int>();
        for (var h = 0; h < headers.Count; h++)
        {
            var key = NormalizeHeader(headers[h]);
            foreach (var kv in Aliases)
                if (!map.ContainsKey(kv.Key) && kv.Value.Contains(key)) { map[kv.Key] = h; break; }
        }
        return map;
    }

    public static DateOnly? ParseDate(string value, bool monthFirst, bool endOfMonth)
    {
        var v = value.Trim();
        var inv = CultureInfo.InvariantCulture;
        if (DateOnly.TryParseExact(v, "yyyy-MM-dd", inv, DateTimeStyles.None, out var iso)) return iso;
        var full = monthFirst ? new[] { "M/d/yyyy", "M-d-yyyy" } : new[] { "d/M/yyyy", "d-M-yyyy", "d.M.yyyy" };
        if (DateOnly.TryParseExact(v, full, inv, DateTimeStyles.None, out var d)) return d;
        // Mes y año (como en el empaque): vencimiento = último día del mes; fabricación = el primero.
        if (DateOnly.TryParseExact(v, new[] { "M/yyyy", "MM/yyyy", "yyyy-MM", "M-yyyy" }, inv, DateTimeStyles.None, out var m))
            return endOfMonth ? new DateOnly(m.Year, m.Month, DateTime.DaysInMonth(m.Year, m.Month)) : m;
        return null;
    }

    internal static decimal? Number(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().TrimStart('$');
        var comma = v.LastIndexOf(',');
        if (comma >= 0 && !v.Contains('.') && v.Length - comma - 1 is 1 or 2) v = v.Remove(comma, 1).Insert(comma, ".");
        return decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    internal static string Normalize(string value)
    {
        var sb = new StringBuilder();
        var space = false;
        foreach (var c in value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    internal static string NormalizeHeader(string value)
    {
        var sb = new StringBuilder();
        foreach (var c in value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    internal static List<string> ParseLine(string line, char sep)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == sep) { result.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }
        result.Add(current.ToString());
        return result;
    }

    private sealed class SerialComparer : IEqualityComparer<(Guid, string)>
    {
        public bool Equals((Guid, string) x, (Guid, string) y) => x.Item1 == y.Item1 && string.Equals(x.Item2, y.Item2, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((Guid, string) o) => HashCode.Combine(o.Item1, o.Item2.ToUpperInvariant());
    }
}
