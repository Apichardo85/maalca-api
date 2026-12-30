namespace Maalca.Domain.Enums;

/// <summary>
/// Secciones de la home de maalca.com que se encienden, apagan y ordenan desde /ops/sitio.
/// HomeV2 no es una sección: es el interruptor "Home nueva publicada" (apagado = la home actual).
/// </summary>
public enum PlatformSectionKey
{
    HomeV2 = 0,
    Hero = 1,
    Pains = 2,
    BusinessTypes = 3,
    Product = 4,
    Fiscal = 5,
    Integrations = 6,
    SelfSignup = 7,
    Faq = 8,
    Closing = 9
}

/// <summary>Tipo de un medio de la plataforma: archivo en Supabase Storage (video o imagen) o un video de YouTube.</summary>
public enum PlatformMediaKind
{
    Video = 0,
    Image = 1,
    YouTube = 2
}

/// <summary>A qué bloque de la home pertenece un PlatformFeature.</summary>
public enum PlatformFeatureGroup
{
    /// <summary>Módulo transversal en "El producto por dentro".</summary>
    Product = 0,
    /// <summary>Fila de "Problema → solución": Title = el dolor, Text = lo que lo resuelve.</summary>
    Pain = 1,
    /// <summary>Bloque de facturación fiscal (e-CF).</summary>
    Fiscal = 2
}
