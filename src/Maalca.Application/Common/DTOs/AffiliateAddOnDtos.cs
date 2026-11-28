namespace Maalca.Application.Common.DTOs;

/// <summary>Extra contratado. TotalMonthlyUsd = MonthlyUsd × Quantity.</summary>
public record AffiliateAddOnDto(
    Guid Id,
    Guid PlatformAddOnId,
    string Key,
    string NameEs,
    int Quantity,
    decimal MonthlyUsd,
    decimal TotalMonthlyUsd,
    DateTime StartedAt,
    DateTime? EndedAt,
    string? Notes,
    string? CreatedBy,
    string? EndedBy);

/// <summary>Extra que se puede contratar desde /ops. SuggestedUsd = lista con el nivel del país del negocio.</summary>
public record AssignableAddOnDto(Guid Id, string Key, string NameEs, decimal ListUsd, decimal SuggestedUsd);

public record AffiliateAddOnsDto(List<AffiliateAddOnDto> Items, List<AssignableAddOnDto> Catalog);

public record AddAffiliateAddOnRequest(Guid PlatformAddOnId, int Quantity, decimal MonthlyUsd, string? Notes);

/// <summary>MRR de las suscripciones de Stripe. SkippedItems: renglones que no se pudieron valorar (otra moneda, precio sin monto).</summary>
public record StripeMrrDto(decimal MrrUsd, int Subscriptions, int SkippedItems);
