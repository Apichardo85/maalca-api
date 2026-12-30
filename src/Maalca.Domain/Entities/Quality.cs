using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>Resultado de una inspección de Calidad.</summary>
public static class QualityResults
{
    public const string Pass = "pass";
    public const string Fail = "fail";
    public const string Observations = "observations";

    public static bool IsValid(string? v) => v is Pass or Fail or Observations;
}

/// <summary>Tipo de parámetro: número con mínimo y máximo, o casilla de sí/no (cumple cuando es sí).</summary>
public static class QualityParameterKinds
{
    public const string Number = "number";
    public const string Check = "check";

    public static bool IsValid(string? v) => v is Number or Check;
}

/// <summary>Salud calculada de un equipo (no se guarda; ver AssetHealthCalculator).</summary>
public static class AssetHealthStates
{
    public const string Ok = "ok";
    public const string Attention = "attention";
    public const string Down = "down";
    public const string OutOfService = "out_of_service";

    public static bool IsValid(string? v) => v is Ok or Attention or Down or OutOfService;
}

/// <summary>
/// Calidad genérica (plan "Equipos en venta y renta", fase E2): un plan con parámetros que se repite cada tantos días.
/// Sirve para cualquier sujeto: un equipo, un vehículo, un lote o el negocio. InventoryItemId = el modelo al que se
/// pensó (para ofrecerlo como plan por defecto); no obliga a nada. "Borrar" = IsActive false.
/// </summary>
public class QualityPlan : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string? Description { get; set; }
    /// <summary>Cada cuántos días toca; null = sin repetición (se inspecciona cuando haga falta).</summary>
    public int? IntervalDays { get; set; }
    public Guid? InventoryItemId { get; set; }
    /// <summary>Si sus inspecciones pueden salir en la página pública de transparencia.</summary>
    public bool IsPublic { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDemo { get; set; }

    public InventoryItem? InventoryItem { get; set; }
    public ICollection<QualityParameter> Parameters { get; set; } = new List<QualityParameter>();
}

/// <summary>Lo que se mide en un plan. Un parámetro con lecturas no se borra: se desactiva.</summary>
public class QualityParameter : BaseEntity
{
    public Guid QualityPlanId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public string? Unit { get; set; }
    public string Kind { get; set; } = QualityParameterKinds.Number;
    public decimal? Min { get; set; }
    public decimal? Max { get; set; }
    public bool IsRequired { get; set; } = true;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public QualityPlan? QualityPlan { get; set; }
}

/// <summary>
/// Una inspección hecha. El sujeto va por llave explícita: AssetId, VehicleId o InventoryLotId, como mucho una
/// (check CK_QualityInspection_OneSubject); ninguna = el negocio. Sin plan = inspección suelta, con resultado a mano.
/// </summary>
public class QualityInspection : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid? QualityPlanId { get; set; }
    public DateOnly InspectedAt { get; set; }
    public string Result { get; set; } = QualityResults.Pass;
    public string? CertificateUrl { get; set; }
    public bool IsPublic { get; set; }
    public string? Notes { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? InventoryLotId { get; set; }
    public Guid? DoneByTeamMemberId { get; set; }
    /// <summary>Orden de servicio en la que se hizo, si la hubo.</summary>
    public Guid? WorkOrderId { get; set; }

    public QualityPlan? QualityPlan { get; set; }
    public Asset? Asset { get; set; }
    public ICollection<QualityReading> Readings { get; set; } = new List<QualityReading>();
}

/// <summary>Una lectura de un parámetro en una inspección. Conforms se calcula al guardar con el rango del parámetro.</summary>
public class QualityReading : BaseEntity
{
    public Guid QualityInspectionId { get; set; }
    public Guid QualityParameterId { get; set; }
    public decimal? NumericValue { get; set; }
    public bool? CheckValue { get; set; }
    public bool Conforms { get; set; }

    public QualityParameter? QualityParameter { get; set; }
}
