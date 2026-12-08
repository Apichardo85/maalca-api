namespace Maalca.Domain.Enums;

/// <summary>Plataforma externa que cobra por el negocio. Agregar una = una clase IExternalCheckoutProvider nueva.</summary>
public enum ExternalCheckoutProvider
{
    Zeffy = 0,
}

/// <summary>Cómo se muestra el formulario externo en la página pública.</summary>
public enum ExternalCheckoutDisplayMode
{
    Modal    = 0, // botón que abre el formulario encima de la página (por defecto)
    Embedded = 1, // formulario incrustado en la sección de donaciones
    Link     = 2, // abre la página del proveedor en otra pestaña
}

/// <summary>Qué progreso muestra MaalCa cuando el cobro es externo.</summary>
public enum ExternalCheckoutProgressSource
{
    Hidden = 0, // MaalCa no muestra barra; el formulario del proveedor ya trae la suya
    MaalCa = 1, // la barra de MaalCa con el monto que el negocio reporta a mano (CommunityImpact)
}
