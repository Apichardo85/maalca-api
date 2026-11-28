namespace Maalca.Domain.Common;

/// <summary>
/// Marca una entidad como "configuración del negocio": cada cambio que pase por SaveChanges queda en el
/// historial (ChangeSet/ChangeRecord) con su valor anterior, y se puede revertir. Es la lista OBLIGATORIA
/// por código de lo que soporte puede tocar con red de seguridad — ver ChangeHistoryInterceptor.
///
/// Requisitos: la entidad hereda de BaseEntity (llave Guid Id) y tiene AffiliateId, o es el propio Affiliate.
/// Lo operativo de alto volumen (pedidos, pagos, citas, inventario) NO se marca: no es configuración.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class VersionedAttribute : Attribute
{
    public VersionedAttribute(string labelEs, string labelEn)
    {
        LabelEs = labelEs;
        LabelEn = labelEn;
    }

    public string LabelEs { get; }
    public string LabelEn { get; }
}

/// <summary>Propiedad de una entidad [Versioned] que no se guarda en el historial (ruido técnico o secretos).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class NotVersionedAttribute : Attribute
{
}
