namespace Maalca.Domain.Entities;

/// <summary>
/// Edición impresa de una obra para la venta directa impresa (imprime y envía Lulu bajo demanda). 1:1 con Work.
/// Los PDF (interior y portada) viven en el almacenamiento privado ("print-files"); aquí solo la ruta. Lulu los
/// revisa (validate-interior / validate-cover) y el resultado queda aquí. PodPackageId sale de tamaño + papel +
/// acabado (blanco y negro, calidad estándar, tapa blanda). PriceUsd: lo que paga el lector por ejemplar, sin envío.
/// </summary>
public class WorkPrintEdition
{
    public Guid WorkId { get; set; }
    public Work Work { get; set; } = null!;

    public string? InteriorPath { get; set; }
    public string? CoverPath { get; set; }

    /// <summary>"0500X0800" | "0525X0800" | "0550X0850" | "0600X0900".</summary>
    public string Trim { get; set; } = "0550X0850";
    /// <summary>"white" | "cream".</summary>
    public string Paper { get; set; } = "cream";
    /// <summary>"matte" | "gloss".</summary>
    public string Finish { get; set; } = "matte";

    public int? PageCount { get; set; }
    public decimal? PriceUsd { get; set; }
    public bool Enabled { get; set; }

    public long? InteriorValidationId { get; set; }
    /// <summary>Estado que devuelve Lulu: VALIDATING | VALIDATED | ERROR (null = sin revisar).</summary>
    public string? InteriorStatus { get; set; }
    public long? CoverValidationId { get; set; }
    /// <summary>NORMALIZING | NORMALIZED | ERROR (null = sin revisar).</summary>
    public string? CoverStatus { get; set; }
    /// <summary>Errores de Lulu, uno por línea.</summary>
    public string? Errors { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
