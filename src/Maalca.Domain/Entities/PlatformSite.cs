using Maalca.Domain.Common;
using Maalca.Domain.Enums;

namespace Maalca.Domain.Entities;

// Contenido de la PLATAFORMA para la home de maalca.com, editable desde /ops/sitio. Ninguna de estas
// entidades tiene AffiliateId: la home no lee clientes. La única relación con un afiliado es el
// espacio demo de MaalCa de cada tipo (Affiliate.IsPlatformDemo), por FK.

/// <summary>Un video o imagen de la plataforma (Supabase Storage, bucket platform-media) o un video de YouTube.</summary>
public class PlatformMedia : BaseEntity
{
    public PlatformMediaKind Kind { get; set; }
    /// <summary>"es" | "en" | null (sirve para los dos idiomas, típico de una imagen).</summary>
    public string? Lang { get; set; }
    /// <summary>https del Storage del proyecto. Requerida para Video e Image; null para YouTube.</summary>
    public string? Url { get; set; }
    /// <summary>Id de 11 caracteres. Requerido para YouTube; null para lo demás.</summary>
    public string? YouTubeId { get; set; }
    public string? PosterUrl { get; set; }
    public int? DurationSeconds { get; set; }
    public string? AltEs { get; set; }
    public string? AltEn { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>La pestaña de un tipo de negocio en la home y su página /soluciones/[tipo]. Uno por BusinessType.</summary>
public class BusinessTypeShowcase : BaseEntity
{
    public BusinessType BusinessType { get; set; }
    public bool IsPublished { get; set; }
    public int SortOrder { get; set; }
    public string? TitleEs { get; set; }
    public string? TitleEn { get; set; }
    public string? SummaryEs { get; set; }
    public string? SummaryEn { get; set; }

    public Guid? VideoEsId { get; set; }
    public PlatformMedia? VideoEs { get; set; }
    public Guid? VideoEnId { get; set; }
    public PlatformMedia? VideoEn { get; set; }

    /// <summary>Espacio demo de MaalCa para "Ver demo en vivo". Debe tener IsPlatformDemo = true.</summary>
    public Guid? DemoAffiliateId { get; set; }
    public Affiliate? DemoAffiliate { get; set; }

    /// <summary>¿Se puede crear un espacio de este tipo desde /onboarding? Lo leen la home, el onboarding y el API.</summary>
    public bool SignupOpen { get; set; }
    /// <summary>Tokens de ModuleCatalog que la home destaca para este tipo ("orders,station,..."). null = los primeros del catálogo.</summary>
    public string? FeaturedModules { get; set; }

    public string? UpdatedBy { get; set; }
}

/// <summary>Un bloque de contenido de la home: módulo transversal, fila de problema → solución o bloque fiscal.</summary>
public class PlatformFeature : BaseEntity
{
    public PlatformFeatureGroup Group { get; set; }
    public bool IsPublished { get; set; }
    public int SortOrder { get; set; }
    public string? TitleEs { get; set; }
    public string? TitleEn { get; set; }
    public string? TextEs { get; set; }
    public string? TextEn { get; set; }
    /// <summary>Códigos ISO de país separados por coma ("DO" o "US,DO"). null = se ve en todos.</summary>
    public string? VisibleCountries { get; set; }

    public Guid? MediaId { get; set; }
    public PlatformMedia? Media { get; set; }

    public string? UpdatedBy { get; set; }
}

/// <summary>Pregunta frecuente de la home.</summary>
public class PlatformFaq : BaseEntity
{
    public string? QuestionEs { get; set; }
    public string? QuestionEn { get; set; }
    public string? AnswerEs { get; set; }
    public string? AnswerEn { get; set; }
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>Visibilidad y orden de una sección de la home. Sin fila = apagada.</summary>
public class PlatformSection : BaseEntity
{
    public PlatformSectionKey Section { get; set; }
    public bool IsVisible { get; set; }
    public int SortOrder { get; set; }
    public string? UpdatedBy { get; set; }
}
