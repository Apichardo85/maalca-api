using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Ajustes de la plataforma MaalCa (una sola fila, Id = 1), editables por el Owner desde /ops.
/// EditorialImprintId: el sello (Affiliate tipo Publisher) cuyo catálogo muestra maalca.com/editorial.
/// </summary>
public class PlatformSettings
{
    public int Id { get; set; } = 1;
    public Guid? EditorialImprintId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedBy { get; set; }
}
