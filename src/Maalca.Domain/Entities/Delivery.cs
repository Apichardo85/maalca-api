using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Entrega hecha en una parada. Los envases (llenos entregados, vacíos recogidos, dañados) viven como
/// <see cref="ContainerMovement"/> con este DeliveryId; los productos vendidos, en <see cref="DeliveryItem"/>;
/// y el cobro en ruta, como <see cref="Payment"/>.
/// </summary>
public class Delivery : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid RouteStopId { get; set; }
    /// <summary>Null en una recogida: quien envía no es cliente hasta que se registra.</summary>
    public Guid? CustomerId { get; set; }
    public DateTime DeliveredAt { get; set; } = DateTime.UtcNow;
    /// <summary>Factura generada por esta entrega (si el negocio factura por entrega). FK a Invoices, SetNull.</summary>
    public Guid? InvoiceId { get; set; }
    /// <summary>Pago cobrado en el momento, si hubo. FK a Payments, SetNull.</summary>
    public Guid? PaymentId { get; set; }
    /// <summary>
    /// Forma de pago acordada en la puerta. "pay_at_destination" (paga en RD) NO crea un Payment: ese dinero todavía no
    /// entró, y los tableros suman todos los Payment como cobrado. Null en las entregas de siempre.
    /// </summary>
    public string? PaymentMethod { get; set; }
    /// <summary>
    /// Lo que se cobró, se reportó o se acordó pagar, con el recargo incluido. Hace falta aquí porque un pago por Zelle o
    /// Cash App sin confirmar y un "paga en RD" todavía no tienen <see cref="Payment"/>. Null en las entregas de siempre.
    /// </summary>
    public decimal? PaymentAmount { get; set; }
    /// <summary>Recargo por pagar en destino, ya sumado en PaymentAmount.</summary>
    public decimal? Surcharge { get; set; }
    /// <summary>Número de confirmación de Zelle o Cash App.</summary>
    public string? PaymentReference { get; set; }
    /// <summary>Foto del comprobante: ruta en el almacenamiento PRIVADO, nunca una URL pública.</summary>
    public string? PaymentProofPath { get; set; }
    /// <summary>Cuándo vio el dueño el dinero en su banco o en Cash App. El Payment se crea en ese momento, no antes.</summary>
    public DateTime? PaymentConfirmedAt { get; set; }
    /// <summary>Quién lo confirmó. Null si fue soporte de MaalCa, que no es miembro del negocio.</summary>
    public Guid? PaymentConfirmedByMapId { get; set; }
    /// <summary>Quién recibió en el cliente (nombre), como constancia.</summary>
    public string? ReceivedBy { get; set; }
    /// <summary>Prueba de entrega: nombre de quien firma, imagen de la firma (https) y fotos (JSON de enlaces https, máx. 10).</summary>
    public string? SignedByName { get; set; }
    public string? SignatureUrl { get; set; }
    public string? PhotosJson { get; set; }
    public string? Notes { get; set; }
    public string? RegisteredBy { get; set; }
    /// <summary>Miembro que registró la entrega, por llave. RegisteredBy queda como etiqueta del historial.</summary>
    public Guid? RegisteredByMapId { get; set; }
    /// <summary>Evita duplicar la entrega si la PWA reintenta con mala señal. Único por negocio.</summary>
    public string? IdempotencyKey { get; set; }

    public RouteStop? RouteStop { get; set; }
    public Customer? Customer { get; set; }
    public UserAffiliateMap? PaymentConfirmedByMap { get; set; }
    public ICollection<DeliveryItem> Items { get; set; } = new List<DeliveryItem>();
}
