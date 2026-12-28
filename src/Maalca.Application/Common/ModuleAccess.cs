using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Common;

/// <summary>
/// Módulo que le corresponde al negocio por su rubro pero que todavía no tiene. RequiredAddOn con valor = se abre
/// contratando ese complemento, no subiendo de plan (RequiredTier no aplica).
/// </summary>
public record LockedModuleDto(string Token, string RequiredTier, string? RequiredAddOn = null);

/// <summary>
/// La ÚNICA regla que decide qué módulos ve un negocio:
///
///   activos = (prendidos para su rubro — ModuleCatalog.FilterActive — ∩ permitidos por su nivel)
///             ∪ cortesías de ops (Affiliate.ModulosCortesia)
///
/// Un módulo con RequiredAddOnKey (Embarques) no mira el nivel: "permitido" es tener contratado su complemento.
///
/// Antes había tres reglas sueltas que no se hablaban (FilterActive sin plan, PlanLimitService con
/// un trial que nunca bloqueaba nada, y BuildCapabilities que miraba solo el enum Plan): un trial
/// vencido conservaba todos los módulos y un trial vigente no podía usar la pantalla.
///
/// Cortesía "*" = el negocio conserva todo lo que tiene prendido, sin mirar el plan (así se
/// protegió a los clientes existentes en la migración ModulePlanRulesAndCortesia).
///
/// Estático a propósito: lo usan servicios que ya tienen AppDbContext, sin tocar su DI. Las reglas
/// (ModulePlanRules) se cachean 10 min y se invalidan al guardar desde /ops/modulos.
/// </summary>
public static class ModuleAccess
{
    public const int TrialDays = 30;
    public const string CourtesyAll = "*";
    private static readonly TimeSpan RulesTtl = TimeSpan.FromMinutes(10);
    private static readonly SemaphoreSlim RulesLock = new(1, 1);
    private static IReadOnlyDictionary<string, PlanTier>? _rules;
    private static DateTime _rulesAt;

    /// <summary>¿Venció el trial de un Starter? (Planes pagados nunca "vencen" aquí.)</summary>
    public static bool IsTrialExpired(Affiliate a)
    {
        if (a.Plan != Plan.Free) return false;
        if (a.TrialOverrideEndsAt.HasValue) return a.TrialOverrideEndsAt.Value < DateTime.UtcNow;
        return a.CreatedAt.AddDays(TrialDays) < DateTime.UtcNow;
    }

    public static DateTime? TrialEndsAt(Affiliate a) =>
        a.Plan != Plan.Free ? null : a.TrialOverrideEndsAt ?? a.CreatedAt.AddDays(TrialDays);

    /// <summary>Starter con trial vigente = Professional (el trial se siente como el plan completo).</summary>
    public static PlanTier GetEffectiveTier(Affiliate a) => a.Plan switch
    {
        Plan.Enterprise => PlanTier.Professional,
        Plan.Entrepreneur => PlanTier.Growth,
        _ => IsTrialExpired(a) ? PlanTier.Starter : PlanTier.Professional,
    };

    public static string PublicTierName(PlanTier tier) => tier.ToString(); // Starter · Growth · Professional

    public static string[] ParseCourtesy(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t == CourtesyAll || ModuleCatalog.Whitelist.Contains(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

    public static async Task<IReadOnlyDictionary<string, PlanTier>> GetRulesAsync(AppDbContext db)
    {
        var cached = _rules;
        if (cached is not null && DateTime.UtcNow - _rulesAt < RulesTtl) return cached;

        await RulesLock.WaitAsync();
        try
        {
            if (_rules is not null && DateTime.UtcNow - _rulesAt < RulesTtl) return _rules;

            var stored = await db.ModulePlanRules.AsNoTracking().ToListAsync();
            var dict = ModuleCatalog.Modules.ToDictionary(m => m.Token, m => m.DefaultMinTier, StringComparer.OrdinalIgnoreCase);
            foreach (var r in stored)
                if (dict.ContainsKey(r.Token)) dict[r.Token] = r.MinTier;

            _rules = dict;
            _rulesAt = DateTime.UtcNow;
            return dict;
        }
        finally
        {
            RulesLock.Release();
        }
    }

    public static void InvalidateRules() => _rules = null;

    public static async Task<string[]> GetActiveModulesAsync(AppDbContext db, Affiliate a)
    {
        var rules = await GetRulesAsync(db);
        return ComputeActive(a, rules, await GetAddOnKeysAsync(db, a));
    }

    private static readonly IReadOnlySet<string> NoAddOns = new HashSet<string>();

    /// <summary>
    /// Complementos vigentes del negocio que abren algún módulo. Solo consulta si tiene prendido un módulo que lo
    /// pida: el resto de los negocios no paga una consulta más en cada carga del espacio.
    /// </summary>
    private static async Task<IReadOnlySet<string>> GetAddOnKeysAsync(AppDbContext db, Affiliate a)
    {
        var needed = ModuleCatalog.FilterActive(a.ModulosActivos, a.BusinessType.ToString())
            .Select(t => ModuleCatalog.Get(t)?.RequiredAddOnKey)
            .OfType<string>()
            .ToList();
        if (needed.Count == 0) return NoAddOns;

        return (await db.AffiliateAddOns.AsNoTracking()
                .Where(x => x.AffiliateId == a.Id && x.EndedAt == null && needed.Contains(x.PlatformAddOn.Key))
                .Select(x => x.PlatformAddOn.Key)
                .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Lo mismo para todos los negocios, en una sola consulta (lista de /ops).</summary>
    public static async Task<ILookup<Guid, string>> GetAddOnKeysByAffiliateAsync(AppDbContext db)
    {
        var keys = ModuleCatalog.Modules.Select(m => m.RequiredAddOnKey).OfType<string>().ToList();
        return (await db.AffiliateAddOns.AsNoTracking()
                .Where(x => x.EndedAt == null && keys.Contains(x.PlatformAddOn.Key))
                .Select(x => new { x.AffiliateId, x.PlatformAddOn.Key })
                .ToListAsync())
            .ToLookup(x => x.AffiliateId, x => x.Key);
    }

    /// <summary>
    /// Versión sin base de datos, con las reglas y los complementos vigentes ya cargados (para listas de negocios).
    /// </summary>
    public static string[] ComputeActive(Affiliate a, IReadOnlyDictionary<string, PlanTier> rules, IEnumerable<string> addOnKeys)
    {
        var bt = a.BusinessType.ToString();
        var selected = ModuleCatalog.FilterActive(a.ModulosActivos, bt);
        var courtesy = ParseCourtesy(a.ModulosCortesia);

        if (courtesy.Contains(CourtesyAll)) return selected;

        var tier = GetEffectiveTier(a);
        // La pantalla no depende del plan: se paga aparte por pantalla (ver GetIncludedScreens).
        // Prendida para su rubro = activa; si no tiene pantallas pagadas, el board sale en pausa.
        var addOns = addOnKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allowed = selected.Where(t => ModuleCatalog.Get(t)?.RequiredAddOnKey is { } addOn
            ? addOns.Contains(addOn)
            : t.Equals(BoardToken, StringComparison.OrdinalIgnoreCase) || tier >= rules.GetValueOrDefault(t, PlanTier.Growth));
        return allowed.Concat(courtesy).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Prendidos para su rubro pero bloqueados por el plan o por falta del complemento: la vitrina muestra el candado.</summary>
    public static async Task<IReadOnlyList<LockedModuleDto>> GetLockedModulesAsync(AppDbContext db, Affiliate a)
    {
        var rules = await GetRulesAsync(db);
        var active = ComputeActive(a, rules, await GetAddOnKeysAsync(db, a)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ModuleCatalog.FilterActive(a.ModulosActivos, a.BusinessType.ToString())
            .Where(t => !active.Contains(t))
            .Select(t => new LockedModuleDto(t, PublicTierName(rules.GetValueOrDefault(t, PlanTier.Growth)),
                ModuleCatalog.Get(t)?.RequiredAddOnKey))
            .ToList();
    }

    public const string BoardToken = "board";

    /// <summary>
    /// Pantallas sin cobro: ningún plan incluye pantallas (decisión 2026-11-24: la pantalla se
    /// cobra siempre aparte, también en el trial). Solo la cortesía de pantalla que se da a mano
    /// desde /ops (ModulosCortesia "board" o "*") cuenta 1. Las pagadas viven en ExtraScreens.
    /// </summary>
    public static int GetIncludedScreens(Affiliate a)
    {
        // Un negocio exonerado tiene 1 pantalla incluida, igual que una cortesía; la 2.ª en adelante se paga.
        if (a.IsBillingExempt) return 1;
        var courtesy = ParseCourtesy(a.ModulosCortesia);
        return courtesy.Contains(CourtesyAll) || courtesy.Contains(BoardToken, StringComparer.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>Pantallas que el negocio puede tener encendidas: cortesía + pagadas.</summary>
    public static int GetScreenAllowance(Affiliate a) => GetIncludedScreens(a) + Math.Max(0, a.ExtraScreens);

    /// <summary>
    /// Pantallas en uso: la base (/{slug}/board) cuenta como la 1.ª cuando el módulo Pantalla está
    /// prendido, más cada pantalla adicional (tabla Screens). La base es la que se enciende primero.
    /// </summary>
    public static int CountScreensInUse(Affiliate a, int extraScreenRows) =>
        (ModuleCatalog.FilterActive(a.ModulosActivos, a.BusinessType.ToString())
            .Contains(BoardToken, StringComparer.OrdinalIgnoreCase) ? 1 : 0) + extraScreenRows;
}
