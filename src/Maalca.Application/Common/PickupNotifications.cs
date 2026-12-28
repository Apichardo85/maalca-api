using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Common;

/// <summary>
/// Pone avisos en cola: una fila por suscripción, en la misma transacción que el hecho que avisa. El envío lo hace
/// PickupNotificationWorker, así el chofer nunca espera por un correo. El índice único (suscripción, evento, parada)
/// impide avisar dos veces aunque la cola sin señal reenvíe.
/// </summary>
public static class PickupNotifications
{
    /// <summary>No guarda: lo hace quien llama. Devuelve cuántos avisos nuevos quedaron en cola.</summary>
    public static async Task<int> EnqueueAsync(AppDbContext db, Guid pickupRequestId, string eventKind, Guid stopId)
    {
        var pending = await db.NotificationSubscriptions
            .Where(s => s.TrackingLink!.PickupRequestId == pickupRequestId && s.RevokedAt == null
                && !db.NotificationDeliveries.Any(d => d.SubscriptionId == s.Id && d.EventKind == eventKind && d.RouteStopId == stopId))
            .Select(s => s.Id).ToListAsync();
        foreach (var id in pending)
            db.NotificationDeliveries.Add(new NotificationDelivery { SubscriptionId = id, EventKind = eventKind, RouteStopId = stopId });
        return pending.Count;
    }

    /// <summary>"Voy en camino" para la próxima recogida, si el negocio lo tiene en automático.</summary>
    public static async Task EnqueueNextStopAsync(AppDbContext db, DeliveryRoute route, Guid finishedStopId)
    {
        var next = route.Stops.Where(s => s.Status == "pending" && s.Id != finishedStopId).OrderBy(s => s.SortOrder).FirstOrDefault();
        if (next?.PickupRequestId is not { } requestId) return;
        var settings = await db.Affiliates.AsNoTracking().Where(a => a.Id == route.AffiliateId).Select(a => a.Settings).FirstOrDefaultAsync();
        if (EmbarquesSettings.Parse(settings).AutoNotifyNextStop)
            await EnqueueAsync(db, requestId, NotificationEventKinds.EnRoute, next.Id);
    }
}
