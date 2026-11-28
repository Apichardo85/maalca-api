using Maalca.Domain.Common;
using Maalca.Domain.Enums;

namespace Maalca.Domain.Entities;

/// <summary>
/// Fase 9 Etapa B — una pantalla adicional del negocio, con su propia URL pública
/// (/{slug}/board/{screenId}). La pantalla "base" (/{slug}/board sin id) NO es una fila
/// de esta tabla — sigue siendo, como antes de Etapa B, los campos del propio Affiliate
/// (Language/BoardTheme/AdFrequency). Screen solo existe para pantallas EXTRA que un
/// negocio agrega (ej. una segunda TV mostrando solo comerciales, o una en inglés).
///
/// Cada override es nullable: null = hereda el default del Affiliate para ese campo.
/// Comerciales (ScreenAd) siguen siendo un pool compartido por afiliado, no por pantalla —
/// todas las pantallas del mismo negocio muestran los mismos comerciales, solo cambia cada
/// cuánto aparecen (AdFrequency) y qué categorías de menú se ven (CategoryFilter).
/// </summary>
[Versioned("Pantalla", "Screen")]
public class Screen : BaseEntity
{
    public Guid AffiliateId { get; set; }
    public Affiliate? Affiliate { get; set; }

    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; } = 0;

    public string? Language { get; set; }
    public BoardTheme? BoardTheme { get; set; }
    /// Plantilla visual (null = hereda Affiliate.BoardLayout).
    public BoardLayout? Layout { get; set; }
    public BoardTransitionEffect? TransitionEffect { get; set; }
    public int? AdFrequency { get; set; }

    /// Nombres de categoría separados por coma — null/vacío = todas las categorías (igual que
    /// hoy). Mismo formato simple que Affiliate.Modules, sin tabla aparte todavía.
    public string? CategoryFilter { get; set; }

    /// Fase 9 Etapa C — qué rota en esta pantalla: menú normal (default), solo comerciales,
    /// o solo items destacados. No es "override de Affiliate" porque el negocio en sí no tiene
    /// este concepto (la pantalla base siempre es menú) — es exclusivo de pantallas extra.
    public ScreenContentMode ContentMode { get; set; } = ScreenContentMode.Menu;

    /// Fase 9 Etapa C — JSON array de ScreenAd.Id. null = hereda todos los comerciales activos
    /// del negocio (comportamiento previo, default). Lista (incluso vacía) = solo esos IDs;
    /// una lista vacía explícita significa "sin comerciales en esta pantalla".
    public string? AdIds { get; set; }

    /// Flyers verticales (BoardLayout.Panels): orientación de esta TV y qué flyer va en cada
    /// espacio (JSON array de BoardPanelDto). null = hereda Affiliate.BoardOrientation/BoardPanels.
    public BoardOrientation? Orientation { get; set; }
    public string? Panels { get; set; }

    /// Muro sincronizado al que pertenece esta TV (null = pantalla suelta, comportamiento previo).
    /// WallCol/WallRow = posición física en el muro (0-based). Se asignan desde ScreenWallService,
    /// no desde UpdateScreenRequest (ese form manda estado completo y los borraría).
    public Guid? WallId { get; set; }
    public ScreenWall? Wall { get; set; }
    public int? WallCol { get; set; }
    public int? WallRow { get; set; }
}
