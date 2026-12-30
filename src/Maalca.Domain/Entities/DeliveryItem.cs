using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>Producto entregado y su precio en el momento (el precio acordado del contrato puede cambiar después).</summary>
public class DeliveryItem : BaseEntity
{
    public Guid DeliveryId { get; set; }
    /// <summary>Producto del catálogo (<see cref="InventoryItem"/>). Sin FK: el historial no debe depender del catálogo.</summary>
    public Guid? ItemId { get; set; }
    /// <summary>Tarifa con la que se cobró el bulto, en una recogida.</summary>
    public Guid? CargoRateId { get; set; }
    /// <summary>Línea declarada que le corresponde. Null = apareció en la puerta sin estar declarado.</summary>
    public Guid? PickupRequestLineId { get; set; }
    /// <summary>Serie entregada (equipo), cuando la línea es una unidad con serie.</summary>
    public Guid? AssetId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }

    public Delivery? Delivery { get; set; }
    public CargoRate? CargoRate { get; set; }
    public PickupRequestLine? PickupRequestLine { get; set; }
    public Asset? Asset { get; set; }
}
