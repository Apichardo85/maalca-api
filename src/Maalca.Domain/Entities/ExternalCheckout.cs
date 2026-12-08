using Maalca.Domain.Common;
using Maalca.Domain.Enums;

namespace Maalca.Domain.Entities;

/// <summary>
/// Cobro hecho por una plataforma externa (Zeffy primero) que la página pública del negocio muestra
/// incrustada, en un modal o como link. El dinero nunca pasa por MaalCa: no hay webhooks ni lectura de
/// pagos, solo el destino.
///
/// Pieza reutilizable: quien cobre por fuera la referencia con su propia FK opcional (hoy
/// Affiliate.DonationExternalCheckoutId; mañana una Causa o un pedido). Nada polimórfico por texto.
///
/// Solo se guarda lo que sale del link ya limpio y validado (proveedor, tipo, slug, idioma), nunca el
/// texto que pegó el usuario ni HTML: el iframe lo arma MaalCa a partir de estos campos.
/// </summary>
[Versioned("Cobro externo", "External checkout")]
public class ExternalCheckout : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public ExternalCheckoutProvider Provider { get; set; } = ExternalCheckoutProvider.Zeffy;
    /// <summary>Tipo de formulario en la ruta del proveedor (Zeffy: "donation-form", "ticketing", ...).</summary>
    public string FormType { get; set; } = string.Empty;
    /// <summary>Identificador de la campaña en la ruta del proveedor, ya limpio.</summary>
    public string CampaignSlug { get; set; } = string.Empty;
    /// <summary>Prefijo de idioma del link original ("en-US"), si traía uno.</summary>
    public string? Locale { get; set; }
    public ExternalCheckoutDisplayMode DisplayMode { get; set; } = ExternalCheckoutDisplayMode.Modal;
    public ExternalCheckoutProgressSource ProgressSource { get; set; } = ExternalCheckoutProgressSource.Hidden;

    public Affiliate? Affiliate { get; set; }
}
