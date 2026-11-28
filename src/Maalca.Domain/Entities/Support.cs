using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Helpdesk de MaalCa: lo que un negocio le pide al equipo de soporte (cambiar un precio, el logo, un
/// comercial, un reporte...). Es genérico a propósito: no depende de ningún módulo ni tipo de negocio,
/// el contexto (módulo y pantalla desde donde se pidió) es solo informativo.
///
/// Puntos: cada solicitud vale el peso de su tipo (SupportRequestType.Weight) y consume del tope mensual
/// del negocio (SupportPlanQuota según su plan, más el add-on de soporte). Pasar el tope NO bloquea: la
/// solicitud entra con prioridad baja y sin tiempo de respuesta garantizado. Las funcionalidades nuevas
/// (IsQuote) no consumen puntos: se cotizan aparte.
/// </summary>
public class SupportTicket : AuditableEntity
{
    /// <summary>Número legible para hablar del ticket ("#42"). Lo genera la base (identity).</summary>
    public int Number { get; set; }

    public Guid AffiliateId { get; set; }
    public Guid RequestTypeId { get; set; }

    /// <summary>Usuario de Supabase que lo pidió (dueño o alguien de su equipo). Null si lo registró soporte.</summary>
    public string? RequestedByUserId { get; set; }
    /// <summary>Solo para mostrar quién lo pidió; el vínculo es RequestedByUserId.</summary>
    public string? RequestedByEmail { get; set; }

    /// <summary>"panel" | "ops" (lo registró soporte a mano) | "email" | "whatsapp".</summary>
    public string Channel { get; set; } = SupportChannels.Panel;

    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Módulo y ruta del panel desde donde se pidió (ej. "catalog", "/space/x/catalog/123").</summary>
    public string? ContextModule { get; set; }
    public string? ContextPath { get; set; }

    /// <summary>Ver SupportStatuses.</summary>
    public string Status { get; set; } = SupportStatuses.New;

    /// <summary>"high" | "normal" | "low". Low = entró pasado el tope del mes.</summary>
    public string Priority { get; set; } = SupportPriorities.Normal;

    /// <summary>Puntos que consume. Copiado del tipo al crear; soporte lo puede subir, bajarlo lo aprueba el Owner.</summary>
    public int Weight { get; set; }

    /// <summary>Copiado del tipo: funcionalidad nueva, se cotiza aparte y no consume puntos.</summary>
    public bool IsQuote { get; set; }

    /// <summary>true si al entrar ya no le alcanzaban los puntos del mes.</summary>
    public bool OverQuota { get; set; }

    /// <summary>Mes (UTC, "yyyy-MM") al que se cargan los puntos.</summary>
    public string Period { get; set; } = string.Empty;

    /// <summary>Colaborador asignado (PlatformAdmin).</summary>
    public Guid? AssignedAdminId { get; set; }

    /// <summary>Peso más bajo propuesto por un colaborador Support; espera la aprobación del Owner.</summary>
    public int? ProposedWeight { get; set; }
    public string? ProposedWeightBy { get; set; }

    /// <summary>Hasta cuándo hay que responder según el plan. Null = sin tiempo garantizado (pasado el tope).</summary>
    public DateTime? DueAt { get; set; }
    public DateTime? FirstResponseAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;

    /// <summary>Soporte intentó un cambio en ROJO (ver ImpactRegistry): espera al admin. El admin lo quita al atenderlo.</summary>
    public bool Escalated { get; set; }
    public DateTime? EscalatedAt { get; set; }

    public Affiliate? Affiliate { get; set; }
    public SupportRequestType? RequestType { get; set; }
    public PlatformAdmin? AssignedAdmin { get; set; }
    public List<SupportTicketMessage> Messages { get; set; } = new();
}

/// <summary>Conversación del ticket. Internal = nota entre colaboradores, el negocio no la ve.</summary>
public class SupportTicketMessage : BaseEntity
{
    public Guid TicketId { get; set; }

    /// <summary>"customer" | "staff" | "system".</summary>
    public string AuthorKind { get; set; } = "customer";
    public string? AuthorUserId { get; set; }
    public string? AuthorEmail { get; set; }

    public string Body { get; set; } = string.Empty;
    public bool Internal { get; set; }

    public SupportTicket? Ticket { get; set; }
}

/// <summary>
/// Catálogo de tipos de solicitud con su peso en puntos. Se edita desde /ops/soporte (Owner). Es de la
/// plataforma, no de un negocio.
/// </summary>
public class SupportRequestType : AuditableEntity
{
    /// <summary>Identificador estable (ej. "logo"). Único.</summary>
    public string Key { get; set; } = string.Empty;
    public string NameEs { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? DescEs { get; set; }
    public string? DescEn { get; set; }
    public int Weight { get; set; }
    /// <summary>Funcionalidad nueva: se cotiza aparte, no consume puntos.</summary>
    public bool IsQuote { get; set; }
    public int SortOrder { get; set; }
    public bool Active { get; set; } = true;

    /// <summary>Nivel de impacto típico de este tipo: "green" | "yellow" | "red" (ver ImpactRegistry).</summary>
    public string ImpactLevel { get; set; } = "green";
    /// <summary>Tokens de IA que suele gastar (ej. un comercial). 0 = no usa IA.</summary>
    public int EstimatedTokens { get; set; }
}

/// <summary>
/// Tope mensual de puntos y tiempo de respuesta. Una fila por plan ("starter", "growth", "professional") y
/// una para el add-on de soporte ("addon"): sus puntos se SUMAN al plan y su tiempo de respuesta lo reemplaza.
/// Se edita desde /ops/soporte (Owner).
/// </summary>
public class SupportPlanQuota : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public int MonthlyPoints { get; set; }
    public int ResponseHours { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>Navegador de un colaborador de MaalCa que aceptó Web Push para avisos de soporte.</summary>
public class PlatformAdminPushSubscription : BaseEntity
{
    public Guid PlatformAdminId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
    public string Lang { get; set; } = "es";

    public PlatformAdmin? PlatformAdmin { get; set; }
}

public static class SupportStatuses
{
    public const string New = "new";
    public const string InProgress = "in_progress";
    public const string WaitingCustomer = "waiting_customer";
    public const string Resolved = "resolved";
    public const string Cancelled = "cancelled";

    public static readonly string[] All = { New, InProgress, WaitingCustomer, Resolved, Cancelled };
    public static readonly string[] Open = { New, InProgress, WaitingCustomer };
}

public static class SupportPriorities
{
    public const string High = "high";
    public const string Normal = "normal";
    public const string Low = "low";
    public static readonly string[] All = { High, Normal, Low };
}

public static class SupportChannels
{
    public const string Panel = "panel";
    public const string Ops = "ops";
    public const string Email = "email";
    public const string WhatsApp = "whatsapp";
    public static readonly string[] All = { Panel, Ops, Email, WhatsApp };
}
