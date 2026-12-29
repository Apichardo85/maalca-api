using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services.Integrations;

/// <summary>
/// Bandeja de salida. Enqueue AGREGA el trabajo al mismo DbContext sin guardar: el que llama hace un solo SaveChanges con
/// su cambio de negocio, así el pedido pagado y su "despachar" quedan juntos o no queda ninguno. La IdempotencyKey sale
/// del id local; si ya hay un trabajo con esa llave para esa conexión, no se encola otro.
/// </summary>
public class IntegrationOutbox
{
    private readonly AppDbContext _db;

    public IntegrationOutbox(AppDbContext db) => _db = db;

    public async Task<IntegrationJob?> EnqueueAsync(
        IntegrationConnection connection,
        IntegrationCapability capability,
        string operation,
        string idempotencyKey,
        string? payload = null,
        ExternalEntityType? subjectType = null,
        Guid? subjectId = null,
        DateTime? notBefore = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(operation) || operation.Length > 60) throw new ArgumentException("Operación inválida.");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 120) throw new ArgumentException("Llave de idempotencia inválida.");
        if (subjectType.HasValue != subjectId.HasValue) throw new ArgumentException("El sujeto del trabajo va con su tipo y su id, o sin ninguno.");

        var key = idempotencyKey.Trim();
        var pending = _db.IntegrationJobs.Local.Any(j => j.ConnectionId == connection.Id && j.IdempotencyKey == key)
            || await _db.IntegrationJobs.AnyAsync(j => j.ConnectionId == connection.Id && j.IdempotencyKey == key, ct);
        if (pending) return null;

        var job = new IntegrationJob
        {
            AffiliateId = connection.AffiliateId,
            ConnectionId = connection.Id,
            Capability = capability,
            Operation = operation.Trim(),
            IdempotencyKey = key,
            Payload = payload,
            NextAttemptAt = notBefore ?? DateTime.UtcNow,
            SubjectType = subjectType,
        };
        switch (subjectType)
        {
            case ExternalEntityType.Order: job.OrderId = subjectId; break;
            case ExternalEntityType.CatalogItem: job.CatalogItemId = subjectId; break;
            case ExternalEntityType.Customer: job.CustomerId = subjectId; break;
            case ExternalEntityType.Payment: job.PaymentId = subjectId; break;
            case ExternalEntityType.Invoice: job.InvoiceId = subjectId; break;
        }
        _db.IntegrationJobs.Add(job);
        return job;
    }
}
