using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

public class Customer : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = "Active"; // Active, Inactive
    public DateTime? LastVisit { get; set; }
    public int TotalVisits { get; set; } = 0;
    /// Pedidos para recoger que nunca vino a buscar (marcados "No vino" en la Estación/Pedidos).
    public int NoShows { get; set; } = 0;

    // ── Llave de contacto: con esto se reconoce al cliente ────────────────────
    // Las calcula Postgres (columnas generadas STORED, migración AddCustomerContactKeys) a partir
    // de Phone/Email. Al ser generadas, NINGÚN camino de escritura puede dejarlas desincronizadas:
    // ni un servicio nuevo que olvide normalizar, ni un UPDATE a mano en la base.
    // Phone/Email siguen guardando lo que escribió el cliente, tal cual, para mostrárselo.
    // La MISMA regla en C# está en ContactKey (Maalca.Domain.Common), para armar la búsqueda.
    /// <summary>Últimos 10 dígitos del teléfono, sin formato. Null si no hay teléfono.</summary>
    public string? PhoneKey { get; private set; }
    /// <summary>Correo en minúsculas, sin espacios al borde. Null si no hay correo.</summary>
    public string? EmailKey { get; private set; }

    // ── Clientes por contrato (Nueva Era / agua y hielo, Fase 1) ─────────────
    // Todos opcionales: un cliente sin ellos se comporta exactamente como antes.
    /// <summary>RNC o cédula del cliente (para la factura fiscal futura).</summary>
    public string? Rnc { get; set; }
    public string? Address { get; set; }
    /// <summary>Ubicación del negocio para ubicarlo en la ruta de reparto.</summary>
    public decimal? GpsLat { get; set; }
    public decimal? GpsLng { get; set; }
    /// <summary>Ruta habitual de reparto. Sin FK por ahora: la entidad Route llega en la Fase 2.</summary>
    public Guid? RouteId { get; set; }
    /// <summary>Frecuencia de cobro: "weekly" | "biweekly" | "monthly". Null = sin ciclo definido.</summary>
    public string? BillingCycle { get; set; }
    /// <summary>Frecuencia de entrega: "daily" | "weekly" | "on_demand". Null = sin definir.</summary>
    public string? DeliveryFrequency { get; set; }
    /// <summary>Días de crédito (ej. 15 o 30). Null/0 = contado.</summary>
    public int? CreditDays { get; set; }
    /// <summary>Lista de precios que aplica a este cliente (PriceList). Sin navegación en esta tarea.</summary>
    public Guid? PriceListId { get; set; }
    /// <summary>
    /// Ficha que podría ser la misma persona o empresa (mismo teléfono o correo de contacto). Se marca al crear la ficha
    /// de un invitado o de una cuenta sin enlazar, en vez de fundirla sola con la existente: el dueño decide en Clientes
    /// si las une (llave a llave) o si son distintas. Null = sin aviso.
    /// </summary>
    public Guid? PossibleDuplicateOfId { get; set; }

    /// <summary>Nombre de la ficha de PossibleDuplicateOfId, para el aviso en Clientes. No se guarda: lo llena la lista.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? PossibleDuplicateOfName { get; set; }

    public Affiliate? Affiliate { get; set; }
}
