namespace Maalca.Domain.Enums;

// Capa común de integraciones (F0). Se guardan como texto (HasConversion<string>) salvo las capacidades, que son
// banderas y van como entero. Agregar valores siempre al final: nunca reordenar ni renombrar.

/// <summary>Para qué sirve un proveedor, en el lenguaje del dueño. Agrupa las tarjetas en Integraciones.</summary>
public enum IntegrationCategory
{
    Pos,            // cobro en mostrador y ventas del local (Clover, Square, Toast)
    OnlinePayment,  // cobro en línea (Stripe, AZUL)
    Delivery,       // entrega local despachada (Uber Direct, DoorDash Drive)
    Shipping,       // etiquetas de paquetería (United Bridge)
    Accounting,     // contabilidad (QuickBooks, Xero, Alegra)
    Fiscal,         // comprobantes fiscales (e-CF)
    Social          // redes (Facebook, Instagram)
}

/// <summary>
/// Lo que el núcleo le pide a una integración. Un proveedor declara las suyas en IntegrationProvider.Capabilities y
/// una conexión puede apagar las que el negocio no quiera usar (IntegrationConnection.Capabilities).
/// </summary>
[Flags]
public enum IntegrationCapability
{
    None = 0,
    PosSales = 1,
    CatalogSync = 2,
    InventorySync = 4,
    OnlinePayment = 8,
    InPersonPayment = 16,
    DeliveryDispatch = 32,
    ShippingLabel = 64,
    AccountingSink = 128,
    FiscalDocuments = 256,
    SocialPublish = 512
}

/// <summary>Cómo se conecta el negocio con el proveedor.</summary>
public enum IntegrationAuthKind
{
    ApiKey,         // llave que el dueño pega (United Bridge)
    MerchantToken,  // token de comerciante: solo para pruebas en Clover
    OAuth           // el dueño autoriza en el sitio del proveedor (Facebook, y Clover/Square desde F1)
}

/// <summary>Qué entidad de MaalCa enlaza una fila de ExternalLink o IntegrationJob. Debe coincidir con la FK llena.</summary>
public enum ExternalEntityType
{
    Order,
    CatalogItem,
    Customer,
    Payment,
    Invoice
}

/// <summary>Entidad cuya fuente de verdad elige el dueño por conexión (SyncPolicy).</summary>
public enum SyncEntity
{
    Catalog,
    Inventory,
    Customer,
    Order,
    Payment,
    Invoice
}

/// <summary>Quién manda en una entidad para una conexión.</summary>
public enum SyncMode
{
    MaalcaWins,     // MaalCa es la fuente; lo externo se actualiza desde aquí
    ExternalWins,   // el sistema del negocio es la fuente; MaalCa refleja
    ReadOnly        // MaalCa solo lee, nunca escribe en el proveedor
}

public enum IntegrationEventStatus
{
    Received,
    Processed,
    Ignored,
    Failed
}

public enum IntegrationJobStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,     // falló y espera su próximo intento (NextAttemptAt)
    Dead        // agotó los intentos: solo vuelve con "Reintentar" desde el panel
}
