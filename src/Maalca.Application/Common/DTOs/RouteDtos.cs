namespace Maalca.Application.Common.DTOs;

public record VehicleDto(
    Guid Id, string Plate, string? Name, int CapacityContainers,
    Guid? DriverId, string? DriverName, string Status, bool IsActive, string? Notes);

public record UpsertVehicleRequest(
    string Plate, string? Name = null, int CapacityContainers = 0,
    Guid? DriverId = null, string? Status = null, bool IsActive = true, string? Notes = null);

public record RouteStopDto(
    Guid Id, Guid? CustomerId, string CustomerName, string? CustomerPhone, string? CustomerAddress,
    int SortOrder, string Status, DateTime? VisitedAt, string? Notes,
    DateTime? ArrivedAt = null, DateTime? DepartedAt = null, decimal? CustomerLat = null, decimal? CustomerLng = null,
    string Kind = "delivery", Guid? PickupRequestId = null, int? PickupCode = null);

public record RouteDto(
    Guid Id, string Name, DateOnly RouteDate,
    Guid? VehicleId, string? VehiclePlate, Guid? DriverId, string? DriverName,
    string Status, int? LoadedFull, DateTime? DepartedAt, DateTime? ClosedAt, string? Notes,
    int StopsTotal, int StopsDone,
    IReadOnlyList<RouteStopDto> Stops);

/// <summary>CustomerIds = paradas en el orden de visita. En una actualización reemplaza las paradas (solo si la ruta aún no salió).</summary>
public record UpsertRouteRequest(
    string Name, DateOnly RouteDate,
    Guid? VehicleId = null, Guid? DriverId = null, string? Notes = null,
    IReadOnlyList<Guid>? CustomerIds = null);

public record StartRouteRequest(int? LoadedFull = null);

public record CloseRouteRequest(bool MarkPendingAsSkipped = false, string? Notes = null);

/// <summary>Status: "skipped" (no se visitó) o "failed" (se intentó y no se pudo: cerrado, no estaba, etc.).</summary>
public record SkipStopRequest(string Status = "skipped", string? Notes = null);

public record DeliveryContainerLine(Guid ContainerTypeId, int Delivered = 0, int Returned = 0, int Damaged = 0);

/// <summary>
/// En una recogida va CargoRateId (y PickupRequestLineId si estaba declarado): el precio lo pone el API con el tarifario y
/// UnitPrice solo cuenta en lo que no tiene precio fijo ("otra cosa" o tarifa por foto).
/// </summary>
public record DeliveryItemInput(Guid? ItemId, string Description, decimal Quantity, decimal UnitPrice,
    Guid? CargoRateId = null, Guid? PickupRequestLineId = null);

public record RegisterDeliveryRequest(
    IReadOnlyList<DeliveryItemInput>? Items = null,
    IReadOnlyList<DeliveryContainerLine>? Containers = null,
    Guid? AnaquelId = null,
    decimal? PaymentAmount = null,
    string? PaymentMethod = null,
    string? ReceivedBy = null,
    string? Notes = null,
    DateTime? DeliveredAt = null,
    string? IdempotencyKey = null,
    string? PaymentReference = null,
    string? PaymentProofPath = null);

public record DeliveryItemDto(Guid? ItemId, string Description, decimal Quantity, decimal UnitPrice, decimal LineTotal,
    Guid? CargoRateId = null, Guid? PickupRequestLineId = null);

public record DeliveryDto(
    Guid Id, Guid RouteStopId, Guid? CustomerId, DateTime DeliveredAt,
    IReadOnlyList<DeliveryItemDto> Items, decimal Total,
    Guid? PaymentId, decimal? PaymentAmount, string? ReceivedBy, string? Notes,
    Guid? InvoiceId = null, string? InvoiceNumber = null);

public record RegisterDeliveryResultDto(DeliveryDto Delivery, bool Duplicate, CustomerContainerBalanceDto? Balance, PickupResultDto? Pickup = null);

/// <summary>Cuadre de la ruta: lo cargado contra lo entregado, lo recogido y lo cobrado.</summary>
public record RouteReconciliationDto(
    Guid RouteId, string Status, int? LoadedFull,
    int DeliveredFull, int ReturnedEmpty, int Damaged,
    /// <summary>Llenos que deben volver a planta: cargados − entregados. Null si no se registró la carga.</summary>
    int? FullRemaining,
    int StopsTotal, int StopsVisited, int StopsSkipped, int StopsFailed, int StopsPending,
    decimal SalesTotal, decimal CollectedCash, decimal CollectedTransfer,
    // Embarques. Zelle y Cash App cuentan como cobrados solo cuando el dueño los confirma; lo demás está en PendingPayments.
    decimal CollectedAtDestination = 0, decimal CollectedZelle = 0, decimal CollectedCashApp = 0,
    int PaymentsToConfirm = 0, decimal AmountToConfirm = 0,
    int PackagesDeclared = 0, int PackagesCollected = 0,
    IReadOnlyList<PickupPaymentDto>? PickupPayments = null);

// ── Hoja de reparto del conductor (PWA) ──────────────────────────────────────

public record DriverAnaquelDto(Guid Id, string QrCode, string? Label, string? Location);

/// <summary>Todo lo que el conductor necesita saber de una parada sin hacer más llamadas: qué envases tiene el cliente,
/// qué anaqueles, cuánto debe y qué precios/cupo tiene pactados.</summary>
/// <summary>Lo que ya se registró en una parada (entrega, envases y cobro): sirve para que la hoja impresa salga llena.</summary>
public record StopResultDto(
    IReadOnlyList<DeliveryItemDto> Items, decimal Total,
    int ContainersDelivered, int ContainersReturned, int ContainersDamaged,
    decimal PaymentAmount, string? PaymentMethod);

public record DriverStopDto(
    RouteStopDto Stop,
    IReadOnlyList<ContainerBalanceItemDto> Containers,
    IReadOnlyList<DriverAnaquelDto> Anaqueles,
    decimal AmountOwed, decimal CreditOnAccount, bool HasOverdue,
    IReadOnlyList<OpenInvoiceDto> OpenInvoices,
    string? ContractNumber, int RacksLoaned, int BottlesLoaned, int? CreditDays,
    System.Text.Json.JsonElement? AgreedPrices,
    StopResultDto? Result = null,
    DriverPickupDto? Pickup = null);

public record DriverSheetDto(
    Guid RouteId, string Name, DateOnly RouteDate, string Status,
    string? VehiclePlate, int? LoadedFull,
    IReadOnlyList<DriverStopDto> Stops,
    IReadOnlyList<ContainerTypeDto> ContainerTypes,
    DateTime GeneratedAt,
    DriverCargoDto? Cargo = null);

public record RouteTemplateStopDto(Guid CustomerId, string CustomerName, string? CustomerAddress, int SortOrder);

/// <summary>Days: 0 = domingo … 6 = sábado (igual que Date.getDay() en JS).</summary>
public record RouteTemplateDto(
    Guid Id, string Name, Guid? VehicleId, string? VehiclePlate, Guid? DriverId, string? DriverName,
    IReadOnlyList<int> Days, bool IsActive, string? Notes, int StopsTotal,
    IReadOnlyList<RouteTemplateStopDto> Stops);

/// <summary>CustomerIds = paradas en orden; en una actualización reemplaza las paradas de la plantilla (no toca rutas ya creadas).</summary>
public record UpsertRouteTemplateRequest(
    string Name, Guid? VehicleId = null, Guid? DriverId = null,
    IReadOnlyList<int>? Days = null, bool IsActive = true, string? Notes = null,
    IReadOnlyList<Guid>? CustomerIds = null);
