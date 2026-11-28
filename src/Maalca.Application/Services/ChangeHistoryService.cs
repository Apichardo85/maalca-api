using System.Text.Json;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Impact;
using Maalca.Infrastructure.Data;
using Maalca.Infrastructure.Data.ChangeHistory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Maalca.Application.Services;

/// <summary>Ver IChangeHistoryService y Infrastructure/Data/ChangeHistory/ChangeHistoryInterceptor.cs.</summary>
public class ChangeHistoryService : IChangeHistoryService
{
    private const int MaxValueLength = 300;

    private readonly AppDbContext _db;

    public ChangeHistoryService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<ChangeSetDto>> ListAsync(Guid affiliateId, int take, DateTime? before)
    {
        take = Math.Clamp(take, 1, 100);
        var q = _db.ChangeSets.AsNoTracking().Where(s => s.AffiliateId == affiliateId);
        if (before.HasValue) q = q.Where(s => s.CreatedAt < before.Value);
        var sets = await q.OrderByDescending(s => s.CreatedAt).Take(take).Include(s => s.Records).ToListAsync();
        return await ToDtosAsync(sets);
    }

    public async Task<IReadOnlyList<ChangeSetDto>> ListForTicketAsync(Guid ticketId)
    {
        var sets = await _db.ChangeSets.AsNoTracking()
            .Where(s => s.SupportTicketId == ticketId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(100)
            .Include(s => s.Records)
            .ToListAsync();
        return await ToDtosAsync(sets);
    }

    public async Task<RevertResultDto> RevertAsync(Guid changeSetId, Guid? affiliateScope, string? actorEmail, bool force)
    {
        var set = await _db.ChangeSets.Include(s => s.Records).FirstOrDefaultAsync(s => s.Id == changeSetId)
            ?? throw new KeyNotFoundException("Cambio no encontrado.");
        if (affiliateScope.HasValue && set.AffiliateId != affiliateScope.Value)
            throw new KeyNotFoundException("Cambio no encontrado.");
        if (set.RevertedAt != null)
            throw new ArgumentException("Este cambio ya fue revertido.");

        var types = VersionedTypes();
        var conflicts = new List<string>();
        var applied = 0;

        using var scope = ChangeHistoryScope.Begin(revertOf: set.Id);

        // Al revés de como se hizo: lo último primero.
        foreach (var record in set.Records.OrderByDescending(r => r.CreatedAt))
        {
            var label = record.EntityName ?? record.EntityType;
            if (!types.TryGetValue(record.EntityType, out var entityType))
            {
                conflicts.Add($"{label}: este tipo de dato ya no se puede revertir.");
                continue;
            }
            if (entityType.ClrType == typeof(Affiliate) && record.Operation != "modified")
            {
                conflicts.Add($"{label}: crear o borrar un negocio no se revierte desde aquí.");
                continue;
            }

            var current = await _db.FindAsync(entityType.ClrType, record.EntityId);
            switch (record.Operation)
            {
                case "modified":
                {
                    if (current == null) { conflicts.Add($"{label}: ya no existe."); break; }
                    var entry = _db.Entry(current);
                    var before = Parse(record.BeforeJson);
                    var after = Parse(record.AfterJson);
                    foreach (var (field, beforeValue) in before)
                    {
                        var prop = entityType.FindProperty(field);
                        if (prop == null || !ChangeHistoryInterceptor.IsTracked(prop)) continue;
                        var now = ChangeHistoryInterceptor.Serialize(entry.Property(field).CurrentValue);
                        var expected = after.TryGetValue(field, out var a) ? a.GetRawText() : null;
                        if (!force && expected != null && now != expected)
                        {
                            conflicts.Add($"{label} · {field}: lo cambiaron después; no se pisó.");
                            continue;
                        }
                        entry.Property(field).CurrentValue = ToClr(beforeValue, prop.ClrType);
                        applied++;
                    }
                    break;
                }
                case "added":
                {
                    if (current == null) break; // ya no está: nada que deshacer
                    _db.Remove(current);
                    applied++;
                    break;
                }
                case "deleted":
                {
                    if (current != null) { conflicts.Add($"{label}: ya existe de nuevo."); break; }
                    var instance = Activator.CreateInstance(entityType.ClrType)
                        ?? throw new ArgumentException($"{label}: no se pudo recrear.");
                    foreach (var (field, value) in Parse(record.BeforeJson))
                    {
                        var prop = entityType.FindProperty(field);
                        if (prop?.PropertyInfo == null || !prop.PropertyInfo.CanWrite) continue;
                        prop.PropertyInfo.SetValue(instance, ToClr(value, prop.ClrType));
                    }
                    _db.Add(instance);
                    applied++;
                    break;
                }
            }
        }

        if (applied == 0)
            return new RevertResultDto(false, 0, conflicts, (await ToDtosAsync(new List<ChangeSet> { set })).Single());

        await _db.SaveChangesAsync();

        set.RevertedAt = DateTime.UtcNow;
        set.RevertedBy = actorEmail;
        set.RevertedByChangeSetId = scope.CreatedChangeSetIds.Count > 0 ? scope.CreatedChangeSetIds[0] : null;
        set.UpdatedAt = DateTime.UtcNow;

        if (set.SupportTicketId.HasValue)
        {
            _db.SupportTicketMessages.Add(new SupportTicketMessage
            {
                TicketId = set.SupportTicketId.Value,
                AuthorKind = "system",
                Internal = true,
                Body = $"Cambio revertido por {actorEmail ?? "soporte"} ({applied} valor(es){(conflicts.Count > 0 ? $", {conflicts.Count} sin tocar" : "")}).",
            });
        }
        await _db.SaveChangesAsync();

        return new RevertResultDto(true, applied, conflicts, (await ToDtosAsync(new List<ChangeSet> { set })).Single());
    }

    // ── Internos ──

    private Dictionary<string, IEntityType> VersionedTypes() =>
        _db.Model.GetEntityTypes()
            .Where(t => ChangeHistoryInterceptor.VersionedInfo(t.ClrType) != null)
            .GroupBy(t => t.ClrType.Name)
            .ToDictionary(g => g.Key, g => g.First());

    private async Task<IReadOnlyList<ChangeSetDto>> ToDtosAsync(List<ChangeSet> sets)
    {
        var ticketIds = sets.Where(s => s.SupportTicketId.HasValue).Select(s => s.SupportTicketId!.Value).Distinct().ToList();
        var numbers = ticketIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.SupportTickets.AsNoTracking().Where(t => ticketIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Number);
        var types = VersionedTypes();

        return sets.Select(s => new ChangeSetDto(
            s.Id, s.AffiliateId, s.CreatedAt, s.ActorEmail, s.ActorKind,
            s.SupportTicketId, s.SupportTicketId.HasValue && numbers.TryGetValue(s.SupportTicketId.Value, out var n) ? n : (int?)null,
            s.RevertOfChangeSetId, s.RevertedAt, s.RevertedBy, s.ImpactLevel,
            s.Records.OrderBy(r => r.CreatedAt).Select(r =>
            {
                var info = types.TryGetValue(r.EntityType, out var t) ? ChangeHistoryInterceptor.VersionedInfo(t.ClrType) : null;
                var fields = Fields(r);
                var touched = Parse(r.AfterJson ?? r.BeforeJson).Keys.ToList();
                var level = ImpactRegistry.LevelOf(r.EntityType, r.Operation, touched);
                // La regla más alta entre los campos tocados explica el nivel (dónde se ve y por qué).
                var rule = r.Operation != "modified"
                    ? ImpactRegistry.RuleFor(r.EntityType, null)
                    : touched.Select(f => ImpactRegistry.RuleFor(r.EntityType, f)).Where(x => x != null)
                        .OrderByDescending(x => x!.Level).FirstOrDefault() ?? ImpactRegistry.RuleFor(r.EntityType, null);
                return new ChangeRecordDto(r.Id, r.EntityType, info?.LabelEs ?? r.EntityType, info?.LabelEn ?? r.EntityType,
                    r.EntityId, r.EntityName, r.Operation, fields, ChangeHistoryInterceptor.LevelKey(level),
                    rule?.SurfacesEs ?? Array.Empty<string>(), rule?.SurfacesEn ?? Array.Empty<string>(), rule?.NoteEs, rule?.NoteEn);
            }).ToList())).ToList();
    }

    private static IReadOnlyList<ChangeFieldDto> Fields(ChangeRecord r)
    {
        var before = Parse(r.BeforeJson);
        var after = Parse(r.AfterJson);
        return before.Keys.Union(after.Keys)
            .Where(k => k != "Id" && k != "AffiliateId")
            .Select(k => new ChangeFieldDto(k,
                before.TryGetValue(k, out var b) ? Clip(b.GetRawText()) : null,
                after.TryGetValue(k, out var a) ? Clip(a.GetRawText()) : null))
            // En una foto completa (alta o baja) los campos vacíos solo hacen ruido.
            .Where(f => r.Operation == "modified" || ((f.Before ?? f.After) is not (null or "null" or "\"\"" or "[]" or "false" or "0")))
            .ToList();
    }

    private static Dictionary<string, JsonElement> Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return new();
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
    }

    private static object? ToClr(JsonElement value, Type clrType) =>
        value.ValueKind == JsonValueKind.Null ? null : JsonSerializer.Deserialize(value.GetRawText(), clrType);

    private static string Clip(string s) => s.Length > MaxValueLength ? s[..MaxValueLength] + "…" : s;
}
