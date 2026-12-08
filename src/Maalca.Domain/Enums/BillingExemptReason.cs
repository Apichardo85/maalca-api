namespace Maalca.Domain.Enums;

/// <summary>
/// Por qué MaalCa no le cobra el plan a un negocio. Null en Affiliate = no está exonerado. Un motivo y no un bool
/// para saber qué se regala y por qué (lo muestra /ops en "Regalado").
/// </summary>
public enum BillingExemptReason
{
    Community = 0, // MaalCa Comunidad: nonprofit, iglesia, centro comunitario (el voluntariado de MaalCa)
    Courtesy  = 1, // Cortesía puntual: familia, piloto, aliado
}
