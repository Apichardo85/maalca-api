using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Lo que la página pública de un autor (Creator) o de un sello (Publisher) muestra además de Identidad y Obras.
/// Una fila por espacio. Todo es texto del dueño del espacio; la plantilla no inventa frases.
///   Autor: su foto, su texto en primera persona y un fragmento de una obra suya.
///   Sello: el manifiesto ("Por qué duende") y la invitación a publicar con su correo.
/// Texto plano con saltos de línea (no HTML): se pinta tal cual, sin saneo que pueda romper versos.
/// </summary>
public class LiteraryProfile : BaseEntity
{
    public Guid AffiliateId { get; set; }

    public string? PhotoUrl { get; set; }
    public string? Bio { get; set; }
    public string? BioEn { get; set; }

    public string? FragmentText { get; set; }
    public string? FragmentTextEn { get; set; }
    /// <summary>Obra de la que sale el fragmento (llave). null si la obra se borra.</summary>
    public Guid? FragmentWorkId { get; set; }

    public string? Manifesto { get; set; }
    public string? ManifestoEn { get; set; }
    public string? SubmissionsText { get; set; }
    public string? SubmissionsTextEn { get; set; }
    public string? SubmissionsEmail { get; set; }

    public Affiliate? Affiliate { get; set; }
}

/// <summary>
/// Colección de un sello (ej. una de poesía, otra de narrativa breve): nombre, género, color de lomo y orden.
/// Una obra entra en una colección por llave (Work.CollectionId) y solo en una de su propio sello.
/// </summary>
public class ImprintCollection : BaseEntity
{
    public Guid ImprintId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string Slug { get; set; } = string.Empty;
    /// <summary>Rótulo del género tal como se muestra ("Poesía", "Cuento y relato").</summary>
    public string? Genre { get; set; }
    public string? GenreEn { get; set; }
    public string? Description { get; set; }
    public string? DescriptionEn { get; set; }
    /// <summary>Color del lomo y de la tarjeta (#RRGGBB).</summary>
    public string Color { get; set; } = "#3A3740";
    public int SortOrder { get; set; }

    public Affiliate? Imprint { get; set; }
}
