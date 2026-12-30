using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Transportista que el negocio usa para despachar (Domex, Caribe Tours, una mensajería). Manual: el despacho escribe la
/// guía. El enlace de rastreo se arma con la plantilla del dueño, https, con {guia} en el lugar del número.
/// </summary>
public class Carrier : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>https://…{guia}… — nunca HTML; la guía va escapada en la URL.</summary>
    public string? TrackingUrlTemplate { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Un envío (paquete o bulto) de un pedido por un transportista. Un pedido puede llevar varios.</summary>
public class Shipment : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid OrderId { get; set; }
    public Guid CarrierId { get; set; }
    public string TrackingNumber { get; set; } = string.Empty;
    /// <summary>Lo que cobró el transportista (costo del negocio, no lo que pagó el cliente).</summary>
    public decimal? Cost { get; set; }
    /// <summary>"shipped" | "delivered" | "returned".</summary>
    public string Status { get; set; } = ShipmentStatuses.Shipped;
    public DateTime ShippedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredAt { get; set; }
    public string? Notes { get; set; }

    public Order? Order { get; set; }
    public Carrier? Carrier { get; set; }
}

public static class ShipmentStatuses
{
    public const string Shipped = "shipped";
    public const string Delivered = "delivered";
    public const string Returned = "returned";
    public static bool IsValid(string? v) => v is Shipped or Delivered or Returned;
}
