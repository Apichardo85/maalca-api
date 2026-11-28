using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Un guardado (SaveChanges) que tocó configuración de un negocio: quién lo hizo, desde dónde (dueño,
/// su equipo, soporte de MaalCa o el sistema), ligado a la solicitud de soporte si lo hizo un colaborador
/// trabajando una. Lo escribe ChangeHistoryInterceptor; nunca se edita salvo para marcarlo revertido.
/// </summary>
public class ChangeSet : BaseEntity
{
    public Guid AffiliateId { get; set; }

    public string? ActorUserId { get; set; }
    public string? ActorEmail { get; set; }

    /// <summary>"owner" | "team" | "support" | "system".</summary>
    public string ActorKind { get; set; } = "system";

    /// <summary>Solicitud de soporte en la que se hizo (modo soporte abierto desde el ticket).</summary>
    public Guid? SupportTicketId { get; set; }

    /// <summary>Si este cambio ES la reversión de otro.</summary>
    public Guid? RevertOfChangeSetId { get; set; }

    public DateTime? RevertedAt { get; set; }
    public string? RevertedBy { get; set; }
    /// <summary>ChangeSet que lo revirtió.</summary>
    public Guid? RevertedByChangeSetId { get; set; }

    /// <summary>Nivel de impacto del guardado (el más alto de lo que tocó): "green" | "yellow" | "red".</summary>
    public string ImpactLevel { get; set; } = "green";

    public List<ChangeRecord> Records { get; set; } = new();
}

/// <summary>
/// Un registro tocado dentro del ChangeSet. Operation: "added" | "modified" | "deleted".
/// BeforeJson/AfterJson: objeto { Propiedad: valor }. En "modified" solo las propiedades que cambiaron;
/// en "added"/"deleted" la foto completa (para poder deshacer).
/// </summary>
public class ChangeRecord : BaseEntity
{
    public Guid ChangeSetId { get; set; }

    /// <summary>Nombre del tipo CLR (ej. "Product"). Debe estar marcado [Versioned].</summary>
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }

    /// <summary>Nombre legible del registro al momento del cambio (ej. el nombre del producto).</summary>
    public string? EntityName { get; set; }

    public string Operation { get; set; } = "modified";
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }

    public ChangeSet? ChangeSet { get; set; }
}
