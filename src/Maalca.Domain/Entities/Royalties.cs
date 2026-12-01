using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Una línea del libro de ventas de un sello: ventas de una obra en un canal, formato y mes. Las ventas directas
/// de MaalCa no se copian aquí (salen de WorkPurchase); aquí van las de fuera (KDP, IngramSpark, Lulu, venta en
/// mano), cargadas a mano o importadas de un CSV. NetAmount es lo que le llegó al sello (lo que reporta la tienda
/// como regalía o ganancia, ya sin su comisión ni el costo de impresión): es la base de la regalía del autor.
/// Obra y autor por llave; el autor queda congelado al cargar la línea.
/// </summary>
public class WorkSale : AuditableEntity
{
    public Guid ImprintId { get; set; }
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;
    public Guid AuthorAffiliateId { get; set; }

    /// <summary>"kdp" | "ingram" | "lulu" | "local" | "other".</summary>
    public string Channel { get; set; } = "other";
    /// <summary>"ebook" | "print" | "audio".</summary>
    public string Format { get; set; } = "ebook";
    /// <summary>Mes de la venta, "yyyy-MM".</summary>
    public string Period { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal? GrossAmount { get; set; }
    public decimal NetAmount { get; set; }
    public string Currency { get; set; } = "USD";
    /// <summary>"manual" | "import".</summary>
    public string Source { get; set; } = "manual";
    public Guid? ImportBatchId { get; set; }
    public string? Note { get; set; }
}

/// <summary>Pago de regalías de un sello a un autor (lo que ya se le pagó; el saldo = devengado − pagado).</summary>
public class RoyaltyPayment : AuditableEntity
{
    public Guid ImprintId { get; set; }
    public Guid AuthorAffiliateId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime PaidAt { get; set; }
    public string? Method { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
}
