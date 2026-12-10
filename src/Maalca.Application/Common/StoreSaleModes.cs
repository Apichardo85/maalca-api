namespace Maalca.Application.Common;

/// <summary>
/// Modo de venta de la tienda pública (Affiliate.StoreSaleMode). Pieza de cualquier negocio con catálogo, no de un tipo:
/// - "buy": carrito y pago, como siempre (default; ningún espacio existente cambia).
/// - "quote": no hay compra directa; el carrito se envía como solicitud de cotización (Proposal con líneas).
/// - "both": se puede comprar o pedir cotización; los productos con PriceOnRequest solo se cotizan.
/// </summary>
public static class StoreSaleModes
{
    public const string Buy = "buy";
    public const string Quote = "quote";
    public const string Both = "both";

    public static bool IsValid(string? mode) => mode is Buy or Quote or Both;

    public static string Normalize(string? mode) => IsValid(mode) ? mode! : Buy;

    /// <summary>¿Se puede comprar directo (carrito → pedido)?</summary>
    public static bool AllowsBuy(string? mode) => Normalize(mode) != Quote;

    /// <summary>¿Se puede pedir cotización desde el carrito?</summary>
    public static bool AllowsQuote(string? mode) => Normalize(mode) != Buy;
}
