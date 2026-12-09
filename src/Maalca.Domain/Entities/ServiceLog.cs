using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

// ── Registro de servicios ─────────────────────────────────────────────────────────────────────
// Pieza genérica para contar lo que un negocio u organización presta (comidas, visitas al ropero,
// lavados, asistencia a clases...) sin datos personales: un número por categoría y por día.
// No está atada a Community ni a NTC: cada negocio define sus servicios y sus categorías en el
// panel. De aquí salen la cifra pública ("comidas servidas este mes") y los reportes a financiadores.
// Todas las relaciones son por FK; los nombres viven una sola vez.

/// <summary>Grupo de categorías reusable entre servicios. Ej. "Edad": Niño 0–17, Adulto 18–59, Mayor 60+.</summary>
[Versioned("Grupo de categorías de servicio", "Service category group")]
public class ServiceCategoryGroup : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public int SortOrder { get; set; }
    public bool IsDemo { get; set; }

    public Affiliate? Affiliate { get; set; }
    public ICollection<ServiceCategory> Categories { get; set; } = new List<ServiceCategory>();
}

/// <summary>Una categoría dentro de un grupo. AffiliateId repetido a propósito: el historial lo exige.</summary>
[Versioned("Categoría de servicio", "Service category")]
public class ServiceCategory : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid GroupId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public int SortOrder { get; set; }
    /// <summary>"Borrar" una categoría con conteos = IsActive false, para no romper reportes viejos.</summary>
    public bool IsActive { get; set; } = true;

    public ServiceCategoryGroup? Group { get; set; }
}

/// <summary>Un servicio que se cuenta. Ej. "Comida sentada", "Visita al ropero".</summary>
[Versioned("Servicio que se cuenta", "Counted service")]
public class ServiceType : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    /// <summary>meal | visit | attendance | other. "meal" alimenta la cifra pública de comidas.</summary>
    public string Unit { get; set; } = "meal";
    /// <summary>Null = se cuenta un solo total, sin categorías.</summary>
    public Guid? CategoryGroupId { get; set; }
    /// <summary>Programa de la página al que pertenece (opcional).</summary>
    public Guid? CommunityProgramId { get; set; }
    /// <summary>Lleva aparte las repeticiones (segundos platos): el Food Bank no las admite en el total.</summary>
    public bool TracksRepeats { get; set; }
    /// <summary>Su total del mes se muestra en la página pública (solo si pasa del umbral).</summary>
    public bool IsPublicCounter { get; set; }
    public int SortOrder { get; set; }
    /// <summary>"Borrar" un servicio con sesiones = IsActive false.</summary>
    public bool IsActive { get; set; } = true;
    public bool IsDemo { get; set; }

    public Affiliate? Affiliate { get; set; }
    public ServiceCategoryGroup? CategoryGroup { get; set; }
    public CommunityProgram? CommunityProgram { get; set; }
}

/// <summary>Un servicio prestado un día concreto (una cena, una mañana de ropero). Operación: no va al historial.</summary>
public class ServiceSession : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid ServiceTypeId { get; set; }
    /// <summary>Día del servicio en la zona horaria del negocio.</summary>
    public DateOnly ServiceDate { get; set; }
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }
    public string? Notes { get; set; }
    /// <summary>Quién abrió el servicio: su acceso al negocio (UserAffiliateMap), llave con llave.</summary>
    public Guid? OpenedByMapId { get; set; }
    public bool IsDemo { get; set; }

    public ServiceType? ServiceType { get; set; }
    public UserAffiliateMap? OpenedBy { get; set; }
    public ICollection<ServiceCount> Counts { get; set; } = new List<ServiceCount>();
}

/// <summary>
/// Conteo de una categoría en una sesión. Se guarda en valor absoluto (no +1): la tablet reenvía el
/// total si se cae el wifi y no se duplica. CategoryId null = total del servicio sin categorías.
/// </summary>
public class ServiceCount : BaseEntity
{
    public Guid SessionId { get; set; }
    public Guid? CategoryId { get; set; }
    public int Count { get; set; }
    public int Repeats { get; set; }
    /// <summary>Hora del dispositivo al tocar; gana el más reciente si llegan dos versiones.</summary>
    public DateTime ClientUpdatedAt { get; set; }

    public ServiceSession? Session { get; set; }
    public ServiceCategory? Category { get; set; }
}
