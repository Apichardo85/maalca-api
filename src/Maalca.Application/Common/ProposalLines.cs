using Maalca.Domain.Entities;

namespace Maalca.Application.Common;

/// <summary>
/// Líneas de una cotización (ProposalItem): limpieza, validación y totales en un solo lugar, así el dashboard, la
/// solicitud desde la tienda y la conversión a pedido calculan lo mismo. Una propuesta sin líneas sigue siendo la de
/// siempre (Amount plano, Subtotal/Tax null).
/// </summary>
public static class ProposalLines
{
    public const int MaxLines = 100;

    /// <summary>
    /// Reemplaza las líneas de <paramref name="proposal"/> por <paramref name="input"/> ya limpias y recalcula
    /// Subtotal, Tax y Amount. Los productos del catálogo deben ser del mismo negocio (<paramref name="ownedItemIds"/>);
    /// uno ajeno se trata como línea libre. Lanza ArgumentException con el motivo.
    /// </summary>
    public static void Replace(Proposal proposal, IEnumerable<ProposalItem>? input, ISet<Guid> ownedItemIds)
    {
        var lines = (input ?? Enumerable.Empty<ProposalItem>()).ToList();
        if (lines.Count > MaxLines) throw new ArgumentException($"Máximo {MaxLines} líneas por cotización.");

        proposal.Items.Clear();
        var order = 0;
        foreach (var l in lines)
        {
            var description = l.Description?.Trim() ?? "";
            if (description.Length == 0) throw new ArgumentException("Cada línea necesita una descripción.");
            if (description.Length > 300) description = description[..300];
            if (l.Quantity <= 0 || l.Quantity > 1_000_000) throw new ArgumentException($"\"{description}\": la cantidad no es válida.");
            if (l.UnitPrice < 0 || l.UnitPrice > 100_000_000) throw new ArgumentException($"\"{description}\": el precio no es válido.");
            if (l.DiscountPercent < 0 || l.DiscountPercent > 100) throw new ArgumentException($"\"{description}\": el descuento va de 0 a 100.");
            if (l.TaxRate < 0 || l.TaxRate > 100) throw new ArgumentException($"\"{description}\": el impuesto va de 0 a 100.");
            var itemId = l.InventoryItemId is { } id && ownedItemIds.Contains(id) ? id : (Guid?)null;
            // Un producto del catálogo se vende por unidades enteras (así pasa tal cual al pedido y al inventario).
            if (itemId is not null && l.Quantity != Math.Floor(l.Quantity))
                throw new ArgumentException($"\"{description}\": un producto del catálogo va en unidades enteras.");

            proposal.Items.Add(new ProposalItem
            {
                ProposalId = proposal.Id,
                InventoryItemId = itemId,
                Description = description,
                Quantity = Math.Round(l.Quantity, 3),
                UnitPrice = Math.Round(l.UnitPrice, 2),
                DiscountPercent = Math.Round(l.DiscountPercent, 2),
                TaxRate = Math.Round(l.TaxRate, 3),
                LineTotal = LineTotal(l.Quantity, l.UnitPrice, l.DiscountPercent),
                SortOrder = order++,
            });
        }
        Recalculate(proposal);
    }

    public static decimal LineTotal(decimal qty, decimal unitPrice, decimal discountPercent) =>
        Math.Round(qty * unitPrice * (1 - discountPercent / 100m), 2, MidpointRounding.AwayFromZero);

    /// <summary>Con líneas: Subtotal = Σ LineTotal, Tax = Σ impuesto por línea, Amount = Subtotal + Tax. Sin líneas: no toca Amount.</summary>
    public static void Recalculate(Proposal proposal)
    {
        if (proposal.Items.Count == 0)
        {
            proposal.Subtotal = null;
            proposal.Tax = null;
            return;
        }
        var subtotal = proposal.Items.Sum(i => i.LineTotal);
        var tax = proposal.Items.Sum(i => Math.Round(i.LineTotal * i.TaxRate / 100m, 2, MidpointRounding.AwayFromZero));
        proposal.Subtotal = subtotal;
        proposal.Tax = tax;
        proposal.Amount = subtotal + tax;
    }
}
