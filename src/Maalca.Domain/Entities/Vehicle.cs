using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>Vehículo de reparto (camión/camioneta) con su conductor habitual.</summary>
public class Vehicle : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Plate { get; set; } = string.Empty;
    /// <summary>Nombre corto para reconocerlo, ej. "Camión 1".</summary>
    public string? Name { get; set; }
    /// <summary>Cuántos envases (botellones) caben. 0 = sin dato.</summary>
    public int CapacityContainers { get; set; } = 0;
    /// <summary>Conductor habitual (<see cref="TeamMember"/>). Llave con SET NULL: borrar al miembro no tumba el vehículo.</summary>
    public Guid? DriverId { get; set; }
    /// <summary>"disponible" | "preparacion" | "en_ruta" | "entrega" | "mantenimiento".</summary>
    public string Status { get; set; } = "disponible";
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    /// <summary>Unidad del odómetro de este vehículo: "km" (por defecto, RD) o "mi".</summary>
    public string OdometerUnit { get; set; } = OdometerUnits.Km;
    /// <summary>Última lectura conocida del odómetro (sube con las rutas y las cargas de combustible).</summary>
    public decimal? Odometer { get; set; }
    /// <summary>Costo fijo opcional por km o milla (seguro, depreciación, gomas), en la unidad del vehículo.</summary>
    public decimal? CostPerDistance { get; set; }
    /// <summary>Plan de Calidad para la inspección antes de salir (llantas, luces, combustible). Null = no se inspecciona.</summary>
    public Guid? InspectionPlanId { get; set; }

    public Affiliate? Affiliate { get; set; }
}

public static class OdometerUnits
{
    public const string Km = "km";
    public const string Mi = "mi";
    public const decimal KmPerMile = 1.609344m;
    public static bool IsValid(string? v) => v is Km or Mi;
}

/// <summary>
/// Carga de combustible de un vehículo, opcionalmente dentro de una ruta y con quién la hizo. Crea su gasto (Expense,
/// categoría combustible) y guarda su llave: Gastos y utilidad la cuenta una vez y Flota lee la carga.
/// </summary>
public class FuelEntry : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public Guid VehicleId { get; set; }
    public Guid? RouteId { get; set; }
    public Guid? TeamMemberId { get; set; }
    public DateTime FilledAt { get; set; } = DateTime.UtcNow;
    public decimal Quantity { get; set; }
    /// <summary>"l" | "gal".</summary>
    public string Unit { get; set; } = FuelUnits.Liters;
    public decimal TotalCost { get; set; }
    public decimal? Odometer { get; set; }
    /// <summary>Foto del recibo, enlace https.</summary>
    public string? ReceiptUrl { get; set; }
    public string? Notes { get; set; }
    public Guid? ExpenseId { get; set; }

    public Vehicle? Vehicle { get; set; }
    public DeliveryRoute? Route { get; set; }
    public TeamMember? TeamMember { get; set; }
    public Expense? Expense { get; set; }
}

public static class FuelUnits
{
    public const string Liters = "l";
    public const string Gallons = "gal";
    public static bool IsValid(string? v) => v is Liters or Gallons;
}
