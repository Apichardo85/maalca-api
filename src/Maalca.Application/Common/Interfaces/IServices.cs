using Maalca.Application.Common.DTOs;
using Maalca.Domain.Entities;

namespace Maalca.Application.Common.Interfaces;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(LoginRequest request);
    Task<RefreshTokenResponse?> RefreshTokenAsync(RefreshTokenRequest request);
}

public interface IAffiliateService
{
    Task<AffiliateDto?> GetAffiliateAsync(Guid affiliateId);
    Task<AffiliatePublicProfileDto?> UpdateProfileAsync(Guid affiliateId, UpdateAffiliateProfileRequest request);
    Task<AffiliateContentDto?> UpdateContentAsync(Guid affiliateId, UpdateAffiliateContentRequest request);
}

public interface ICustomerService
{
    Task<PaginatedResponse<Customer>> GetCustomersAsync(Guid affiliateId, int page = 1, int limit = 20, string? search = null, string? status = null);
    Task<Customer?> GetCustomerAsync(Guid affiliateId, Guid id);
    Task<Customer> CreateCustomerAsync(Guid affiliateId, Customer customer);
    Task<Customer?> UpdateCustomerAsync(Guid affiliateId, Guid id, Customer customer);
    Task<bool> DeleteCustomerAsync(Guid affiliateId, Guid id);

    /// <summary>
    /// Tarea #244 — dedup por AffiliateId+Phone, mismo patrón que ya usaba
    /// PublicBookingService.CreatePublicAppointmentAsync antes de esta tarea (ahora centralizado
    /// acá para que Queue/Reservations/Proposals lo reusen también). Sin teléfono no hay forma de
    /// deduplicar, así que devuelve null.
    /// </summary>
    Task<Customer?> ResolveOrCreateCustomerAsync(Guid affiliateId, string name, string? phone);

    /// <summary>Igual que el anterior pero reconociendo también por correo (lo usan los pedidos del
    /// storefront, donde el cliente puede dejar teléfono, correo o los dos).</summary>
    Task<Customer?> ResolveOrCreateCustomerAsync(Guid affiliateId, string name, string? phone, string? email);

    /// <summary>Busca al cliente por su llave de contacto SIN crearlo (null = todavía no es cliente
    /// de este negocio). Lo usan las validaciones que necesitan saber si ya lo conocen ANTES de
    /// aceptar el pedido, para no dejar un cliente a medias si el pedido se rechaza.</summary>
    Task<Customer?> FindCustomerAsync(Guid affiliateId, string? phone, string? email);

    /// <summary>Tarea #245 — incrementa TotalVisits y marca LastVisit cuando una cita/fila/reserva
    /// vinculada a este cliente llega a "Completed"/"completed".</summary>
    Task MarkVisitCompletedAsync(Guid customerId);
}

public interface IAppointmentService
{
    Task<PaginatedResponse<Appointment>> GetAppointmentsAsync(Guid affiliateId, DateTime? date = null, string? status = null, int page = 1);
    Task<Appointment?> GetAppointmentAsync(Guid affiliateId, Guid id);
    Task<Appointment> CreateAppointmentAsync(Guid affiliateId, Appointment appointment);
    Task<Appointment?> UpdateAppointmentAsync(Guid affiliateId, Guid id, Appointment appointment);
    Task<Appointment?> UpdateAppointmentStatusAsync(Guid affiliateId, Guid id, string status);
    Task<bool> DeleteAppointmentAsync(Guid affiliateId, Guid id);
}

public interface IServiceService
{
    Task<List<Maalca.Domain.Entities.Service>> GetServicesAsync(Guid affiliateId, string? category = null, string? status = null);
    Task<Maalca.Domain.Entities.Service?> GetServiceAsync(Guid affiliateId, Guid id);
    Task<Maalca.Domain.Entities.Service> CreateServiceAsync(Guid affiliateId, Maalca.Domain.Entities.Service service);
    Task<Maalca.Domain.Entities.Service?> UpdateServiceAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.Service service);
    Task<bool> DeleteServiceAsync(Guid affiliateId, Guid id);
}

public interface IActivityService
{
    // upcomingOnly=true (usado por la pagina publica) filtra StartsAt >= ahora (UTC) y
    // IsActive=true; el dashboard pide upcomingOnly=false para poder editar/archivar eventos
    // pasados tambien.
    Task<List<Maalca.Domain.Entities.Activity>> GetActivitiesAsync(Guid affiliateId, bool upcomingOnly = false);
    Task<Maalca.Domain.Entities.Activity?> GetActivityAsync(Guid affiliateId, Guid id);
    Task<Maalca.Domain.Entities.Activity> CreateActivityAsync(Guid affiliateId, Maalca.Domain.Entities.Activity activity);
    Task<Maalca.Domain.Entities.Activity?> UpdateActivityAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.Activity activity);
    Task<bool> DeleteActivityAsync(Guid affiliateId, Guid id);
}

public interface ICommunityProgramService
{
    // activeOnly=true (usado por la pagina publica) filtra IsActive=true, igual patron que
    // ICausaService.GetCausasAsync -- el dashboard pide activeOnly=false para poder editar/
    // archivar programas inactivos tambien.
    Task<List<Maalca.Domain.Entities.CommunityProgram>> GetProgramsAsync(Guid affiliateId, bool activeOnly = false);
    Task<Maalca.Domain.Entities.CommunityProgram?> GetProgramAsync(Guid affiliateId, Guid id);
    Task<Maalca.Domain.Entities.CommunityProgram> CreateProgramAsync(Guid affiliateId, Maalca.Domain.Entities.CommunityProgram program);
    Task<Maalca.Domain.Entities.CommunityProgram?> UpdateProgramAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.CommunityProgram program);
    Task<bool> DeleteProgramAsync(Guid affiliateId, Guid id);
}

public interface ICausaService
{
    Task<List<Maalca.Domain.Entities.Causa>> GetCausasAsync(Guid affiliateId, bool activeOnly = false);
    Task<Maalca.Domain.Entities.Causa?> GetCausaAsync(Guid affiliateId, Guid id);
    Task<Maalca.Domain.Entities.Causa> CreateCausaAsync(Guid affiliateId, Maalca.Domain.Entities.Causa causa);
    Task<Maalca.Domain.Entities.Causa?> UpdateCausaAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.Causa causa);
    Task<bool> DeleteCausaAsync(Guid affiliateId, Guid id);
}

public interface IInventoryService
{
    Task<PaginatedResponse<InventoryItem>> GetInventoryAsync(Guid affiliateId, string? category = null, string? status = null, int page = 1, string? search = null, bool? lowStock = null);
    Task<InventoryItem?> GetInventoryItemAsync(Guid affiliateId, Guid id);
    Task<InventoryItem> CreateInventoryItemAsync(Guid affiliateId, InventoryItem item);
    Task<InventoryItem?> UpdateInventoryItemAsync(Guid affiliateId, Guid id, InventoryItem item);
    Task<bool> DeleteInventoryItemAsync(Guid affiliateId, Guid id);
    Task<InventoryMovement> CreateMovementAsync(Guid affiliateId, InventoryMovement movement);

    /// <summary>Historial de movimientos de un item — antes se guardaban pero no había forma de
    /// volver a verlos (solo existía el POST).</summary>
    Task<PaginatedResponse<InventoryMovement>> GetMovementsAsync(Guid affiliateId, Guid itemId, int page = 1);

    /// <summary>Valor total del inventario + lista de items en stock bajo — usado por Inventario
    /// y por la alerta del Dashboard.</summary>
    Task<InventorySummaryDto> GetSummaryAsync(Guid affiliateId);

    /// <summary>Lista liviana (sin paginar) de todos los items para emparejar fotos en bloque.</summary>
    Task<List<InventoryPhotoIndexDto>> GetPhotoIndexAsync(Guid affiliateId);

    Task<string> ExportCsvAsync(Guid affiliateId);
    Task<InventoryCsvImportResultDto> ImportCsvAsync(Guid affiliateId, string csvContent, string mode = "skip");

    // Receta (Restaurante) — Product (plato) -> [InventoryItem, cantidad]. Reemplazo total de la
    // lista por PUT (no PATCH incremental) — más simple para el editor de plato, que siempre manda
    // el estado completo de la receta.
    Task<List<RecipeItemDto>> GetRecipeAsync(Guid affiliateId, Guid productId);
    Task<List<RecipeItemDto>> SetRecipeAsync(Guid affiliateId, Guid productId, List<RecipeItemInput> items);
}

/// <summary>
/// Grupos de modificadores reutilizables (Restaurante) — ej. un solo grupo "Guarnición" enlazado
/// a los 8 items de Fritura en vez de duplicar cada plato en "sin guarnición"/"con guarnición".
/// Reemplazo total por PUT al asignar grupos a un producto, mismo patrón que Receta.
/// </summary>
public interface IModifierService
{
    Task<List<ModifierGroupDto>> GetGroupsAsync(Guid affiliateId);
    Task<ModifierGroupDto?> GetGroupAsync(Guid affiliateId, Guid id);
    Task<ModifierGroupDto> CreateGroupAsync(Guid affiliateId, CreateModifierGroupRequest request);
    Task<ModifierGroupDto?> UpdateGroupAsync(Guid affiliateId, Guid id, UpdateModifierGroupRequest request);
    Task<bool> DeleteGroupAsync(Guid affiliateId, Guid id);

    Task<List<ModifierGroupDto>> GetProductModifierGroupsAsync(Guid affiliateId, Guid productId);
    Task<List<ModifierGroupDto>> SetProductModifierGroupsAsync(Guid affiliateId, Guid productId, List<Guid> modifierGroupIds);

    // Batch load para catálogo (dashboard y público) — un solo query para N productos, sin N+1
    // (mismo patrón que ingredientsByProduct en PublicCatalogService.GetCatalogAsync).
    Task<Dictionary<Guid, List<PublicModifierGroupDto>>> GetModifierGroupsForProductsAsync(Guid affiliateId, List<Guid> productIds);
}

public interface IQueueService
{
    Task<List<QueueEntry>> GetQueueAsync(Guid affiliateId);
    Task<QueueEntry> AddToQueueAsync(Guid affiliateId, QueueEntry entry);
    Task<QueueEntry?> UpdateQueueEntryAsync(Guid affiliateId, Guid id, string status, Guid? barberId = null);
}

public interface ITeamService
{
    Task<List<TeamMember>> GetTeamAsync(Guid affiliateId, string? department = null, string? status = null);
    Task<TeamMember?> GetTeamMemberAsync(Guid affiliateId, Guid id);
    Task<TeamMember> CreateTeamMemberAsync(Guid affiliateId, TeamMember member);
    Task<TeamMember?> UpdateTeamMemberAsync(Guid affiliateId, Guid id, TeamMember member);
    Task<bool> DeleteTeamMemberAsync(Guid affiliateId, Guid id);
}

/// <summary>Ponche de entrada/salida + nómina calculada — ver TimeEntry.cs.</summary>
public interface ITimeClockService
{
    Task<List<PonchePickerMemberDto>?> GetPonchePickerAsync(string slug);
    Task<ClockResultDto> ClockAsync(string slug, Guid teamMemberId, string pin);
    Task<List<TimeEntry>> GetTimeEntriesAsync(Guid affiliateId, Guid? teamMemberId, DateTime? from, DateTime? to);
    Task<TimeEntry?> UpdateTimeEntryAsync(Guid affiliateId, Guid id, UpdateTimeEntryRequest request);
    Task<bool> DeleteTimeEntryAsync(Guid affiliateId, Guid id);
    Task<PayrollReportDto> GetPayrollAsync(Guid affiliateId, DateTime from, DateTime to);
    Task<string> RegeneratePinAsync(Guid affiliateId, Guid teamMemberId);
}

/// <summary>Tareas asignadas a miembros del equipo — ver StaffTask.cs.</summary>
public interface IStaffTaskService
{
    Task<List<StaffTask>> GetTasksAsync(Guid affiliateId, Guid? teamMemberId, string? status);
    Task<StaffTask> CreateTaskAsync(Guid affiliateId, StaffTaskRequest request);
    Task<StaffTask?> UpdateTaskAsync(Guid affiliateId, Guid id, StaffTaskRequest request);
    Task<StaffTask?> UpdateTaskStatusAsync(Guid affiliateId, Guid id, string status);
    Task<bool> DeleteTaskAsync(Guid affiliateId, Guid id);
}

public interface IProductService
{
    Task<PaginatedResponse<Product>> GetProductsAsync(Guid affiliateId, string? category = null, string? status = null);
    Task<Product?> GetProductAsync(Guid affiliateId, Guid id);
    Task<Product> CreateProductAsync(Guid affiliateId, Product product);
    Task<Product?> UpdateProductAsync(Guid affiliateId, Guid id, Product product);
    Task<bool> DeleteProductAsync(Guid affiliateId, Guid id);
}

public interface IInvoiceService
{
    Task<PaginatedResponse<Invoice>> GetInvoicesAsync(Guid affiliateId, string? status = null, DateTime? dateFrom = null, DateTime? dateTo = null);
    Task<Invoice?> GetInvoiceAsync(Guid affiliateId, Guid id);
    Task<Invoice> CreateInvoiceAsync(Guid affiliateId, Invoice invoice, List<InvoiceItem>? items = null, Guid? replacesInvoiceId = null, string? actorId = null, string? actorName = null);
    Task<Invoice?> UpdateInvoiceAsync(Guid affiliateId, Guid id, Invoice invoice, List<InvoiceItem>? items = null, string? actorId = null, string? actorName = null);
    Task<bool> DeleteInvoiceAsync(Guid affiliateId, Guid id);

    /// <summary>
    /// Genera un link de cobro real (Stripe Checkout, direct charge en la cuenta conectada del
    /// afiliado) para una factura existente — igual patrón que OrderService.CreatePosCheckoutAsync.
    /// "Marcar pagada" manual (cash/transferencia/Zelle) sigue existiendo aparte, sin tocar esto.
    /// Null si la factura no existe; lanza InvalidOperationException si el afiliado no tiene
    /// Stripe Connect activo (mensaje pensado para mostrarse tal cual al usuario).
    /// </summary>
    Task<string?> CreateInvoiceCheckoutAsync(Guid affiliateId, Guid invoiceId, string successUrl, string cancelUrl, string? actorId = null, string? actorName = null);

    /// <summary>Confirma el pago desde el webhook de Stripe Connect (checkout.session.completed) —
    /// fuente de verdad real, ver StripeConnectService.HandleWebhookEventAsync.</summary>
    Task ConfirmFromWebhookAsync(string checkoutSessionId, string? paymentIntentId);

    /// <summary>Anula una factura (no se borra ni se edita el original — documento financiero).
    /// Queda Status=Cancelled + VoidedAt/VoidReason. Null si no existe; InvalidOperationException
    /// si ya estaba anulada.</summary>
    Task<Invoice?> VoidInvoiceAsync(Guid affiliateId, Guid id, string reason, string? actorId = null, string? actorName = null);
}

public interface IAuditLogService
{
    /// <summary>Registra una acción en el log de actividad. No lanza excepciones — un fallo acá
    /// nunca debe tumbar la operación real que se está auditando (se traga el error y sigue).</summary>
    Task LogAsync(Guid? affiliateId, string action, string entityType, Guid? entityId, string description, string? actorId = null, string? actorName = null, object? metadata = null);

    Task<PaginatedResponse<AuditLogEntry>> GetLogsAsync(Guid affiliateId, string? entityType = null, Guid? entityId = null, int page = 1, int pageSize = 50);
}

public interface IMetricsService
{
    Task<object> GetMetricsAsync(Guid affiliateId);
}

/// <summary>
/// Reserva pública (sin login) — usada por el widget de agenda en las plantillas públicas
/// (restaurant/barber/service). Resuelve el afiliado por slug (igual que IPublicCatalogService)
/// en vez de por Guid, porque el visitante nunca tiene un affiliateId ni un JWT.
/// </summary>
public interface IPublicBookingService
{
    Task<List<PublicTeamMemberDto>?> GetPublicTeamAsync(string affiliateSlug);
    Task<List<PublicServiceDto>?> GetPublicServicesAsync(string affiliateSlug);
    Task<PublicBusyTimesDto?> GetPublicBusyTimesAsync(string affiliateSlug, DateTime date);
    Task<PublicAppointmentResultDto> CreatePublicAppointmentAsync(string affiliateSlug, CreatePublicAppointmentRequest request);
    Task<PublicTableReservationResultDto> CreatePublicTableReservationAsync(string affiliateSlug, CreatePublicTableReservationRequest request);
    /// <summary>Walk-in "Ahora mismo" desde la página pública — crea un QueueEntry (Channel="web"),
    /// no un Appointment. Solo tiene sentido para Barbería hoy (única con módulo "queue").</summary>
    Task<PublicQueueEntryResultDto> CreatePublicQueueEntryAsync(string affiliateSlug, CreatePublicQueueEntryRequest request);

    /// <summary>Tarea #246 — "gestiona tu cita" sin login, por Appointment.Token. Mismo patrón
    /// que Proposal.Token/GetPublicProposalAsync.</summary>
    Task<PublicAppointmentManageDto?> GetPublicAppointmentByTokenAsync(Guid token);
    Task<PublicAppointmentManageDto> ConfirmPublicAppointmentAsync(Guid token);
    Task<PublicAppointmentManageDto> CancelPublicAppointmentAsync(Guid token);
    Task<PublicAppointmentManageDto> ReschedulePublicAppointmentAsync(Guid token, DateTime date, string time);
}

/// <summary>
/// CRUD de reservas de mesa para el dashboard — separado de IAppointmentService a propósito.
/// Ver TableReservation.cs.
/// </summary>
/// <summary>Task #192 — bloqueo manual de horario, ver TimeBlock.cs.</summary>
public interface ITimeBlockService
{
    Task<List<TimeBlock>> GetTimeBlocksAsync(Guid affiliateId, DateTime? from = null, DateTime? to = null);
    Task<TimeBlock> CreateTimeBlockAsync(Guid affiliateId, TimeBlock block);
    Task<bool> DeleteTimeBlockAsync(Guid affiliateId, Guid id);
}

/// <summary>Task #194 — propuestas de servicio con aceptación pública, ver Proposal.cs.</summary>
public interface IProposalService
{
    Task<List<Proposal>> GetProposalsAsync(Guid affiliateId);
    Task<Proposal?> GetProposalAsync(Guid affiliateId, Guid id);
    Task<Proposal> CreateProposalAsync(Guid affiliateId, Proposal proposal);
    // Solo en borrador (Draft): una vez enviada, lo que el cliente ve no cambia por debajo.
    Task<Proposal?> UpdateProposalAsync(Guid affiliateId, Guid id, Proposal input);
    // Cotización aceptada con productos del catálogo → pedido pendiente (idempotente: devuelve el que ya exista).
    Task<Order?> ConvertToOrderAsync(Guid affiliateId, Guid id);
    Task<Proposal?> SendProposalAsync(Guid affiliateId, Guid id);
    Task<bool> DeleteProposalAsync(Guid affiliateId, Guid id);
    Task<Proposal?> GetPublicProposalAsync(Guid token);
    // ip/userAgent: capturados server-side por el endpoint desde HttpContext (tarea #335) —
    // nunca confiados del body del cliente. Nullable porque algunos entornos/proxies no los exponen.
    Task<Proposal> AcceptPublicProposalAsync(Guid token, string signedByName, string? ip, string? userAgent);
}

public interface ITableReservationService
{
    Task<PaginatedResponse<TableReservation>> GetReservationsAsync(Guid affiliateId, DateTime? date = null, string? status = null, int page = 1);
    Task<TableReservation?> GetReservationAsync(Guid affiliateId, Guid id);
    Task<TableReservation> CreateReservationAsync(Guid affiliateId, TableReservation reservation);
    Task<TableReservation?> UpdateReservationAsync(Guid affiliateId, Guid id, TableReservation reservation);
    Task<TableReservation?> UpdateReservationStatusAsync(Guid affiliateId, Guid id, string status);
    Task<bool> DeleteReservationAsync(Guid affiliateId, Guid id);
}

public interface ILeadService
{
    Task<object> GetOverviewMetricsAsync();
    Task<Lead> CreatePropertyLeadAsync(Lead lead);
    Task<Lead> CreateCirisonicLeadAsync(Lead lead);
}
