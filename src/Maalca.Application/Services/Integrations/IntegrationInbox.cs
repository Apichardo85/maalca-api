using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services.Integrations;

/// <summary>
/// Bandeja de entrada de la capa de integraciones. Guarda el aviso crudo ANTES de procesarlo y devuelve si era nuevo.
/// El INSERT ... ON CONFLICT se apoya en el índice único (ConnectionId, ExternalEventId): si el proveedor reintenta el
/// mismo webhook, o dos réplicas del API lo reciben a la vez, solo una fila queda y solo se procesa una vez.
/// </summary>
public class IntegrationInbox
{
    private readonly AppDbContext _db;

    public IntegrationInbox(AppDbContext db) => _db = db;

    /// <returns>true si el evento es nuevo; false si ya estaba guardado.</returns>
    public async Task<bool> RecordAsync(Guid affiliateId, Guid connectionId, string externalEventId, string eventType, string payload, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(externalEventId)) throw new ArgumentException("El evento no trae id externo.");
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var status = nameof(IntegrationEventStatus.Received);
        var eventId = Trim(externalEventId.Trim(), 200);
        var type = Trim(string.IsNullOrWhiteSpace(eventType) ? "unknown" : eventType.Trim(), 100);
        var inserted = await _db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO ""IntegrationEvents""
                (""Id"", ""AffiliateId"", ""ConnectionId"", ""ExternalEventId"", ""EventType"", ""Payload"", ""Status"", ""Attempts"", ""ReceivedAt"", ""CreatedAt"")
            VALUES ({id}, {affiliateId}, {connectionId}, {eventId}, {type}, {payload}, {status}, 0, {now}, {now})
            ON CONFLICT (""ConnectionId"", ""ExternalEventId"") DO NOTHING", ct);
        return inserted == 1;
    }

    private static string Trim(string value, int max) => value.Length <= max ? value : value[..max];
}
