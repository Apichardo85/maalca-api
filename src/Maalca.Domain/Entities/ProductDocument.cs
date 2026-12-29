using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Documento de un producto del catálogo: ficha técnica, registro sanitario, certificado o manual (PDF o imagen en el
/// almacenamiento de MaalCa; aquí solo la URL y el nombre). IsPublic = se descarga desde la página pública; si no, solo
/// lo ve el dueño (ej. un registro sanitario que se manda con la cotización). ExpiresAt sirve para avisar antes de que
/// venza un registro.
/// </summary>
public class ProductDocument : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid InventoryItemId { get; set; }
    /// <summary>"datasheet" | "sanitary_registration" | "certificate" | "manual".</summary>
    public string Kind { get; set; } = "datasheet";
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string Url { get; set; } = string.Empty;
    public DateOnly? ExpiresAt { get; set; }
    public bool IsPublic { get; set; } = true;
    public int SortOrder { get; set; }
    public bool IsDemo { get; set; }
    /// <summary>0 sin aviso, 1 avisado por vencer, 2 avisado vencido. Lo sube el aviso diario de vencimientos.</summary>
    public short AlertStage { get; set; }

    public InventoryItem? InventoryItem { get; set; }
}
