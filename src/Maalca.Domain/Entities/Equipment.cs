using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Sede de un cliente (clínica, hospital, sucursal) con su dirección y GPS. Un cliente puede tener varias; los equipos,
/// las rentas y las órdenes de servicio apuntan a una sede. Pieza genérica: sirve a cualquier negocio con clientes.
/// </summary>
public class CustomerSite : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid CustomerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public decimal? GpsLat { get; set; }
    public decimal? GpsLng { get; set; }
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDemo { get; set; }
    public Affiliate? Affiliate { get; set; }
    public Customer? Customer { get; set; }
}

/// <summary>
/// Bitácora de un equipo: recibido, vendido, devuelto, asignado, movido, instalado, retirado o nota. Cada evento guarda la
/// llave de lo que lo causó (pedido o factura por ahora; órdenes de servicio y rentas llegan en E3 y E4), como mucho una.
/// </summary>
public class AssetEvent : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid AssetId { get; set; }
    public string Type { get; set; } = AssetEventTypes.Note;
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    /// <summary>Cliente y sede en el momento del evento (para leer la historia sin reconstruirla).</summary>
    public Guid? CustomerId { get; set; }
    public Guid? CustomerSiteId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Asset? Asset { get; set; }
}
