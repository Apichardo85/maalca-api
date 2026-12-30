using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Ruta de reparto de un día: qué vehículo y conductor la hacen y a qué clientes visitan, en orden.
/// (Se llama DeliveryRoute para no chocar con Route de ASP.NET.)
/// </summary>
public class DeliveryRoute : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly RouteDate { get; set; }
    public Guid? VehicleId { get; set; }
    /// <summary>Conductor de esta ruta (<see cref="TeamMember"/>); por defecto el del vehículo. Llave a TeamMembers, SET NULL al borrarlo.</summary>
    public Guid? DriverId { get; set; }
    /// <summary>"planned" | "loading" | "in_progress" | "completed" | "cancelled".</summary>
    public string Status { get; set; } = "planned";
    /// <summary>Envases llenos cargados al salir de planta (para conciliar al cerrar).</summary>
    public int? LoadedFull { get; set; }
    public DateTime? DepartedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    /// <summary>Odómetro al salir y al cerrar, en la unidad del vehículo. Distancia de la ruta = final − inicial.</summary>
    public decimal? OdometerStart { get; set; }
    public decimal? OdometerEnd { get; set; }
    /// <summary>Inspección del vehículo hecha antes de salir (motor de Calidad, con VehicleId). Si no cumple, avisa; no bloquea.</summary>
    public Guid? PreDepartureInspectionId { get; set; }
    public string? Notes { get; set; }
    /// <summary>Ruta fija de la que salió (null si se armó a mano). Única por (plantilla, fecha): evita duplicar el día.</summary>
    public Guid? TemplateId { get; set; }

    /// <summary>Código del enlace para pedir recogida en esta ruta: /{slug}/r/{código}.</summary>
    public string? PublicCode { get; set; }
    public bool AcceptsPublicRequests { get; set; }
    public Guid? PickupZoneId { get; set; }
    public TimeOnly? WindowStart { get; set; }
    public TimeOnly? WindowEnd { get; set; }

    public Affiliate? Affiliate { get; set; }
    public ServiceZone? PickupZone { get; set; }
    public Vehicle? Vehicle { get; set; }
    public ICollection<RouteStop> Stops { get; set; } = new List<RouteStop>();
    /// <summary>Quién más va en la ruta: técnico y ayudante (y el chofer, igual a DriverId).</summary>
    public ICollection<RouteCrewMember> Crew { get; set; } = new List<RouteCrewMember>();
}

/// <summary>Miembro del equipo que va en una ruta, con su papel. Único por (ruta, miembro).</summary>
public class RouteCrewMember : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid RouteId { get; set; }
    public Guid TeamMemberId { get; set; }
    /// <summary>"driver" | "technician" | "helper".</summary>
    public string Role { get; set; } = RouteCrewRoles.Helper;

    public DeliveryRoute? Route { get; set; }
    public TeamMember? TeamMember { get; set; }
}

public static class RouteCrewRoles
{
    public const string Driver = "driver";
    public const string Technician = "technician";
    public const string Helper = "helper";
    public static bool IsValid(string? v) => v is Driver or Technician or Helper;
}
