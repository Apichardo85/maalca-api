using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Extra de MaalCa contratado por un negocio (ej. Soporte 24/7, Publicaciones en redes). Une Affiliate y
/// PlatformAddOn por llave, nunca por nombre. Lo que se cobra por Stripe (plan, pantallas) NO va aquí: eso ya
/// lo dice la suscripción; esto es lo que MaalCa cobra aparte.
///
/// MonthlyUsd es el precio PACTADO por unidad al contratarlo (puede ser el de lista, el de RD o uno negociado):
/// si el catálogo sube después, el negocio sigue con lo que firmó. Terminar = EndedAt (no se borra), así queda
/// el historial y el MRR solo cuenta los activos.
/// </summary>
public class AffiliateAddOn : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Affiliate Affiliate { get; set; } = null!;

    public Guid PlatformAddOnId { get; set; }
    public PlatformAddOn PlatformAddOn { get; set; } = null!;

    public int Quantity { get; set; } = 1;
    public decimal MonthlyUsd { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }

    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public string? EndedBy { get; set; }
}
