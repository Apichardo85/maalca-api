using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Contrato entre un sello (Affiliate de tipo Publisher, ej. Duende Ediciones) y un autor (Affiliate de tipo
/// Creator, ej. CiriWhispers). El sello es su propio espacio: su login, su editor, su Stripe y su catálogo.
/// El autor conserva el suyo. Este registro los enlaza por llave, nunca por nombre.
///
/// Flujo: el sello invita (invited) → el autor acepta (active) o rechaza (declined). El sello puede
/// terminarlo (ended); al terminar, las obras de ese autor dejan de salir con el sello (Work.ImprintId = null).
/// Regla que sostiene todo lo demás: Work.ImprintId apunta a un sello solo si hay contrato activo con su autor
/// (o si la obra es del propio sello). Lo valida WorkService al guardar.
///
/// Regalías y derechos se guardan ya para que el reparto de ventas (Stripe Connect) los lea después.
/// </summary>
public class ImprintAuthor : AuditableEntity
{
    public Guid ImprintId { get; set; }
    public Guid AuthorId { get; set; }

    /// <summary>"invited" | "active" | "declined" | "ended".</summary>
    public string Status { get; set; } = "invited";

    /// <summary>Porcentaje del neto de cada venta que va al autor.</summary>
    public decimal RoyaltyEbookPercent { get; set; }
    public decimal RoyaltyPrintPercent { get; set; }
    /// <summary>Derechos que el autor cede, separados por coma: "ebook,print,audio,translation".</summary>
    public string Rights { get; set; } = "ebook";

    public DateTime? StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public string? Notes { get; set; }

    public DateTime? RespondedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    public Affiliate? Imprint { get; set; }
    public Affiliate? Author { get; set; }
}

/// <summary>
/// Invitación de un sello a alguien que todavía no tiene espacio de autor: se manda por correo con un enlace
/// firmado (id de esta fila). Al reclamarla desde su espacio de autor (nuevo o existente) se crea el contrato
/// ImprintAuthor con estos términos en estado "invited", y el autor lo acepta o rechaza en su panel como siempre.
/// Enlace por llave: ClaimedAuthorId y ContractId; el correo solo sirve para entregar el enlace.
/// </summary>
public class ImprintInvitation : AuditableEntity
{
    public Guid ImprintId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? Name { get; set; }

    public decimal RoyaltyEbookPercent { get; set; }
    public decimal RoyaltyPrintPercent { get; set; }
    public string Rights { get; set; } = "ebook";
    public DateTime? StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public string? Notes { get; set; }

    /// <summary>"pending" | "claimed" | "revoked".</summary>
    public string Status { get; set; } = "pending";
    public Guid? ClaimedAuthorId { get; set; }
    public Guid? ContractId { get; set; }
    public DateTime? ClaimedAt { get; set; }
    public DateTime? LastSentAt { get; set; }

    public Affiliate? Imprint { get; set; }
}

/// <summary>
/// Plantilla del contrato de edición de un sello. Una por sello; sin fila se usa la plantilla base de MaalCa.
/// El texto lleva etiquetas {{Clave}} que se llenan con los términos de cada contrato (ImprintAuthor) al firmar.
/// Hay versión en español y en inglés: el autor firma la que lee, y esa es la que queda guardada.
/// </summary>
public class ImprintContractTemplate : AuditableEntity
{
    public Guid ImprintId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? TitleEn { get; set; }
    public string? BodyEn { get; set; }
    /// <summary>Quién firma por el sello (nombre y cargo). Sale en el bloque de firmas.</summary>
    public string? SignerName { get; set; }

    public Affiliate? Imprint { get; set; }
}

/// <summary>
/// Firma de un contrato de edición: copia exacta del texto que el autor leyó (título, cuerpo, idioma, huella
/// SHA-256), quién firmó y desde dónde. Nunca se edita: si el sello cambia los términos, el contrato vuelve a
/// invitación y hace falta una firma nueva; las anteriores quedan como historia.
/// </summary>
public class ImprintContractSignature : BaseEntity
{
    public Guid ContractId { get; set; }
    public string Language { get; set; } = "es";
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string DocumentHash { get; set; } = string.Empty;
    public string SignedByName { get; set; } = string.Empty;
    public string? SignedByEmail { get; set; }
    /// <summary>Usuario de Supabase que firmó (sub del token).</summary>
    public string? SignedByUserId { get; set; }
    public string? ImprintSignerName { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTime SignedAt { get; set; }

    public ImprintAuthor? Contract { get; set; }
}
