using Maalca.Domain.Entities;

namespace Maalca.Application.Common.Integrations;

// Puertos de la capa de integraciones (F0). El núcleo nunca llama a un proveedor por nombre: encola un trabajo con una
// capacidad y una operación, o recibe un evento ya guardado. Cada proveedor implementa solo los puertos que usa y se
// registra en DI por su llave (IntegrationProvider.Key). Mismo patrón que IPaymentProvider e IFiscalProvider.

/// <summary>Un aviso ya separado del cuerpo que mandó el proveedor. ExternalEventId es el id del evento en el proveedor.</summary>
public record InboundIntegrationEvent(string ExternalEventId, string EventType, string Payload);

/// <summary>
/// Verifica y separa los webhooks de un proveedor. La firma se calcula sobre el cuerpo crudo, tal como llegó, y se compara
/// en tiempo constante. Un proveedor sin webhooks (AZUL, Toast en solo lectura) no implementa esto: se lee por sondeo.
/// </summary>
public interface IIntegrationWebhookVerifier
{
    string ProviderKey { get; }
    bool Verify(IntegrationConnection connection, string rawBody, IReadOnlyDictionary<string, string> headers, string requestUrl);
    IReadOnlyList<InboundIntegrationEvent> Parse(string rawBody);
}

/// <summary>Aplica en el núcleo un evento guardado en la bandeja de entrada.</summary>
public interface IIntegrationEventHandler
{
    string ProviderKey { get; }
    Task HandleAsync(IntegrationEvent evt, IntegrationConnection connection, CancellationToken ct);
}

/// <summary>Ejecuta contra el proveedor una operación de la bandeja de salida ("dispatch", "push-invoice"...).</summary>
public interface IIntegrationJobHandler
{
    string ProviderKey { get; }
    string Operation { get; }
    Task HandleAsync(IntegrationJob job, IntegrationConnection connection, CancellationToken ct);
}

/// <summary>
/// Falla de un proveedor al procesar un trabajo o evento. Transient = vale la pena reintentar (timeout, 5xx, límite de
/// peticiones). Una falla no transitoria (credencial revocada, datos rechazados) deja el trabajo muerto en el primer intento.
/// </summary>
public class IntegrationException : Exception
{
    public bool Transient { get; }
    public IntegrationException(string message, bool transient, Exception? inner = null) : base(message, inner) => Transient = transient;
}
