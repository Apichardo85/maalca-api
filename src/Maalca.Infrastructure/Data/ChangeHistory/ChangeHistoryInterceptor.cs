using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using Maalca.Domain.Common;
using Maalca.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Maalca.Infrastructure.Data.ChangeHistory;

/// <summary>Quién está guardando. Lo resuelve la API desde los claims del request; null = sistema (workers, arranque).</summary>
/// <param name="Kind">"owner" | "team" | "support".</param>
/// <param name="ActiveAffiliateId">Negocio activo del request: el ticket solo se liga a cambios de ESE negocio.</param>
public sealed record ChangeActor(string UserId, string? Email, string Kind, Guid? ActiveAffiliateId, Guid? SupportTicketId);

public interface IChangeActorProvider
{
    ChangeActor? Current();
}

/// <summary>
/// Contexto ambiental de un guardado (AsyncLocal): hoy solo marca que lo que se guarda es la reversión de
/// otro ChangeSet, y devuelve los ChangeSet creados. Se usa con <c>using var scope = ChangeHistoryScope.Begin(...)</c>.
/// </summary>
public sealed class ChangeHistoryScope : IDisposable
{
    private static readonly AsyncLocal<ChangeHistoryScope?> Ambient = new();
    private readonly ChangeHistoryScope? _previous;

    private ChangeHistoryScope(Guid? revertOf)
    {
        RevertOf = revertOf;
        _previous = Ambient.Value;
        Ambient.Value = this;
    }

    public static ChangeHistoryScope? Current => Ambient.Value;
    public static ChangeHistoryScope Begin(Guid? revertOf = null) => new(revertOf);

    public Guid? RevertOf { get; }
    public List<Guid> CreatedChangeSetIds { get; } = new();

    public void Dispose() => Ambient.Value = _previous;
}

/// <summary>
/// Historial de configuración: en cada SaveChanges, toda entidad marcada [Versioned] que se agrega, cambia o
/// borra queda en un ChangeSet (uno por negocio afectado) con sus valores anteriores, para poder ver quién
/// cambió qué y revertirlo. Corre dentro del mismo guardado (misma transacción) y nunca tumba el guardado
/// real: si algo falla aquí, se registra y sigue.
/// </summary>
public sealed class ChangeHistoryInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<string> IgnoredProperties = new(StringComparer.Ordinal)
    {
        "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy",
    };

    private static readonly string[] NameProperties = { "Name", "NameEs", "Title", "DisplayName", "Label" };

    private static readonly ConcurrentDictionary<Type, VersionedAttribute?> VersionedCache = new();
    private static readonly ConcurrentDictionary<(Type, string), bool> PropertyCache = new();

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly IChangeActorProvider _actors;

    public ChangeHistoryInterceptor(IChangeActorProvider actors) => _actors = actors;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public static VersionedAttribute? VersionedInfo(Type clrType) =>
        VersionedCache.GetOrAdd(clrType, t => t.GetCustomAttribute<VersionedAttribute>(inherit: false));

    /// <summary>¿Esta propiedad entra en el historial? (no técnica, no marcada [NotVersioned], no sombra).</summary>
    public static bool IsTracked(IProperty property) =>
        PropertyCache.GetOrAdd((property.DeclaringType.ClrType, property.Name), _ =>
            !IgnoredProperties.Contains(property.Name)
            && property.PropertyInfo != null
            && property.PropertyInfo.GetCustomAttribute<NotVersionedAttribute>(inherit: true) == null);

    public static string Serialize(object? value) => JsonSerializer.Serialize(value, Json);

    private void Capture(DbContext? context)
    {
        if (context == null) return;
        try
        {
            context.ChangeTracker.DetectChanges();
            var entries = context.ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                            && VersionedInfo(e.Metadata.ClrType) != null)
                .ToList();
            if (entries.Count == 0) return;

            // Un negocio que se borra en este mismo guardado se lleva su historial (FK en cascada): no se escribe.
            var deletedAffiliates = context.ChangeTracker.Entries<Affiliate>()
                .Where(e => e.State == EntityState.Deleted)
                .Select(e => e.Entity.Id)
                .ToHashSet();

            var actor = SafeActor();
            var scope = ChangeHistoryScope.Current;
            var sets = new Dictionary<Guid, ChangeSet>();

            foreach (var entry in entries)
            {
                var affiliateId = ResolveAffiliateId(entry);
                if (affiliateId == null || deletedAffiliates.Contains(affiliateId.Value)) continue;
                if (entry.Property("Id").CurrentValue is not Guid entityId) continue;

                var props = entry.Properties.Where(p => IsTracked(p.Metadata)).ToList();
                string operation;
                Dictionary<string, object?>? before = null, after = null;

                switch (entry.State)
                {
                    case EntityState.Added:
                        operation = "added";
                        after = props.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue);
                        break;
                    case EntityState.Deleted:
                        operation = "deleted";
                        before = props.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue);
                        break;
                    default:
                        operation = "modified";
                        var changed = props.Where(p => p.IsModified && Serialize(p.OriginalValue) != Serialize(p.CurrentValue)).ToList();
                        if (changed.Count == 0) continue;
                        before = changed.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue);
                        after = changed.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue);
                        break;
                }

                if (!sets.TryGetValue(affiliateId.Value, out var set))
                {
                    set = new ChangeSet
                    {
                        AffiliateId = affiliateId.Value,
                        ActorUserId = actor?.UserId,
                        ActorEmail = actor?.Email,
                        ActorKind = actor?.Kind ?? "system",
                        SupportTicketId = actor?.SupportTicketId != null && actor.ActiveAffiliateId == affiliateId ? actor.SupportTicketId : null,
                        RevertOfChangeSetId = scope?.RevertOf,
                    };
                    sets[affiliateId.Value] = set;
                }

                set.Records.Add(new ChangeRecord
                {
                    ChangeSetId = set.Id,
                    EntityType = entry.Metadata.ClrType.Name,
                    EntityId = entityId,
                    EntityName = NameOf(entry),
                    Operation = operation,
                    BeforeJson = before == null ? null : Serialize(before),
                    AfterJson = after == null ? null : Serialize(after),
                });
            }

            foreach (var set in sets.Values)
            {
                context.Add(set);
                scope?.CreatedChangeSetIds.Add(set.Id);
            }
        }
        catch (Exception ex)
        {
            // El historial nunca debe impedir que el negocio guarde.
            Console.Error.WriteLine($"[ChangeHistory] capture failed: {ex.Message}");
        }
    }

    private ChangeActor? SafeActor()
    {
        try { return _actors.Current(); }
        catch { return null; }
    }

    private static Guid? ResolveAffiliateId(EntityEntry entry)
    {
        if (entry.Entity is Affiliate a) return a.Id;
        var prop = entry.Metadata.FindProperty("AffiliateId");
        if (prop == null) return null;
        var value = entry.State == EntityState.Deleted ? entry.Property(prop.Name).OriginalValue : entry.Property(prop.Name).CurrentValue;
        return value as Guid?;
    }

    private static string? NameOf(EntityEntry entry)
    {
        foreach (var name in NameProperties)
        {
            var prop = entry.Metadata.FindProperty(name);
            if (prop == null || prop.ClrType != typeof(string)) continue;
            var value = (entry.State == EntityState.Deleted ? entry.Property(name).OriginalValue : entry.Property(name).CurrentValue) as string;
            if (!string.IsNullOrWhiteSpace(value)) return value.Length > 200 ? value[..200] : value;
        }
        return null;
    }
}
