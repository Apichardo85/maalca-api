using Maalca.Domain.Common;

namespace Maalca.Domain.Entities;

/// <summary>
/// Habilidad del equipo que el negocio define (manejo de equipo médico, cadena de frío, carga pesada…). Los clientes la
/// piden con <see cref="CustomerRequirement"/> y la ruta avisa si su tripulación no la cubre. Se desactiva, no se borra.
/// </summary>
public class Skill : AuditableEntity
{
    public Guid AffiliateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public bool IsActive { get; set; } = true;
}

public class TeamMemberSkill : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid TeamMemberId { get; set; }
    public Guid SkillId { get; set; }

    public TeamMember? TeamMember { get; set; }
    public Skill? Skill { get; set; }
}

/// <summary>Lo que un cliente pide de quien lo visita; con sede, solo en esa sede.</summary>
public class CustomerRequirement : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? CustomerSiteId { get; set; }
    public Guid SkillId { get; set; }

    public Customer? Customer { get; set; }
    public CustomerSite? CustomerSite { get; set; }
    public Skill? Skill { get; set; }
}
