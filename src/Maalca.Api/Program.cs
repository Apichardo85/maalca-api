using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Api.Middleware;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Auth;
using Maalca.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Database
// PendingModelChangesWarning: desde EF Core 9, Database.Migrate() lanza excepción si el modelo
// no coincide con AppDbContextModelSnapshot. Aquí varias migraciones están escritas a mano y no
// actualizan el snapshot (p. ej. IntegrationConnections), así que sin esto el API no arranca.
// Ignorarlo conserva el comportamiento que tenía con EF Core 8.
// Historial de configuración: cada guardado de una entidad [Versioned] queda con quién, cuándo y el valor
// anterior (ver Infrastructure/Data/ChangeHistory). El interceptor es singleton y saca el actor del request.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<Maalca.Infrastructure.Data.ChangeHistory.IChangeActorProvider, Maalca.Api.Middleware.HttpChangeActorProvider>();
builder.Services.AddSingleton<Maalca.Infrastructure.Data.ChangeHistory.ChangeHistoryInterceptor>();
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
        .ConfigureWarnings(w => w.Ignore(
            Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning))
        .AddInterceptors(sp.GetRequiredService<Maalca.Infrastructure.Data.ChangeHistory.ChangeHistoryInterceptor>()));

// JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"] ?? "MaalcaSecretKey12345678901234567890";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "maalca-api";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "maalca-web";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// Application Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAffiliateService, AffiliateService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<ITableReservationService, TableReservationService>();
builder.Services.AddScoped<ITimeBlockService, TimeBlockService>();
builder.Services.AddScoped<IProposalService, ProposalService>();
builder.Services.AddScoped<IProposalDocumentService, ProposalDocumentService>();
builder.Services.AddScoped<ICustomerDuplicateService, CustomerDuplicateService>();
builder.Services.AddScoped<IServiceService, ServiceService>();
builder.Services.AddScoped<IActivityService, ActivityService>();
builder.Services.AddScoped<ICommunityProgramService, CommunityProgramService>();
builder.Services.AddScoped<IVehicleListingService, VehicleListingService>();
builder.Services.AddScoped<IVehicleLeadService, VehicleLeadService>();
builder.Services.AddScoped<ICausaService, CausaService>();
builder.Services.AddScoped<IOwnerNotificationService, OwnerNotificationService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<Maalca.Application.Inventory.InventoryUnitService>();
// Aviso diario de lotes y documentos por vencer (ver Workers/InventoryExpiryWorker).
builder.Services.AddScoped<Maalca.Application.Inventory.InventoryExpiryNotifier>();
builder.Services.AddScoped<Maalca.Application.Inventory.ReceiptCsvImport>();
builder.Services.AddScoped<Maalca.Application.Equipment.EquipmentService>();
builder.Services.AddScoped<Maalca.Application.Quality.QualityService>();
builder.Services.AddScoped<Maalca.Application.Equipment.WorkOrderService>();
builder.Services.AddScoped<Maalca.Application.Services.FleetService>();
builder.Services.AddScoped<Maalca.Application.Services.CrewSkillService>();
builder.Services.AddScoped<Maalca.Application.Services.ShipmentService>();
builder.Services.AddScoped<Maalca.Application.Equipment.RentalService>();
builder.Services.AddScoped<Maalca.Application.Equipment.EquipmentMaintenanceNotifier>();
builder.Services.AddScoped<Maalca.Application.Equipment.EquipmentDemoService>();
builder.Services.AddScoped<Maalca.Application.Equipment.EquipmentCsvImport>();
builder.Services.AddHostedService<Maalca.Api.Workers.InventoryExpiryWorker>();
// Preventivos de equipos: crea las órdenes que vencen pronto (ver Workers/EquipmentMaintenanceWorker).
builder.Services.AddHostedService<Maalca.Api.Workers.EquipmentMaintenanceWorker>();
builder.Services.AddScoped<IModifierService, ModifierService>();
builder.Services.AddScoped<ICommunityService, CommunityService>();
builder.Services.AddScoped<IQueueService, QueueService>();
builder.Services.AddScoped<ITeamService, TeamService>();
builder.Services.AddScoped<ITimeClockService, TimeClockService>();
builder.Services.AddScoped<IStaffTaskService, StaffTaskService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<Maalca.Application.Common.Interfaces.IQueueRealtimeNotifier, Maalca.Api.Hubs.SignalRQueueRealtimeNotifier>();
builder.Services.AddScoped<IMetricsService, MetricsService>();
builder.Services.AddScoped<ILeadService, LeadService>();
builder.Services.AddScoped<IAffiliateMapService, AffiliateMapService>();
builder.Services.AddScoped<IBillingExemptNotifier, BillingExemptNotifier>();
builder.Services.AddScoped<IPlatformAdminService, PlatformAdminService>();
builder.Services.AddScoped<IPublicCatalogService, PublicCatalogService>();
builder.Services.AddScoped<IOnboardingService, OnboardingService>();
builder.Services.AddScoped<IPlanLimitService, PlanLimitService>();
builder.Services.AddScoped<ICatalogCrudService, CatalogCrudService>();
builder.Services.AddScoped<IMilestoneService, MilestoneService>();
builder.Services.AddScoped<ICanalService, CanalService>();
builder.Services.AddScoped<IInteractionEventService, InteractionEventService>();
builder.Services.AddScoped<IStripeBillingService, StripeBillingService>();
builder.Services.AddScoped<IStripeConnectService, StripeConnectService>();
builder.Services.AddScoped<IOrderNotificationService, OrderNotificationService>();
builder.Services.AddScoped<IAffiliateBrandResolver, AffiliateBrandResolver>();
builder.Services.AddScoped<ITestModeHeader, TestModeHeader>();
builder.Services.AddScoped<INotificationSettingsService, NotificationSettingsService>();
builder.Services.AddScoped<IAppointmentNotificationService, AppointmentNotificationService>();
builder.Services.AddScoped<IInvoiceNotificationService, InvoiceNotificationService>();
builder.Services.AddScoped<IReservationNotificationService, ReservationNotificationService>();
builder.Services.AddScoped<ICommunitySignupNotificationService, CommunitySignupNotificationService>();
builder.Services.AddScoped<ICommunitySignupService, CommunitySignupService>();
builder.Services.AddScoped<IProposalNotificationService, ProposalNotificationService>();
builder.Services.AddScoped<Maalca.Application.Common.Interfaces.IOrderRealtimeNotifier, Maalca.Api.Hubs.SignalROrderRealtimeNotifier>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<Maalca.Application.Common.Payments.IPaymentProvider, Maalca.Application.Services.Payments.StripePaymentProvider>();
builder.Services.AddScoped<Maalca.Application.Common.Payments.IPaymentProviderResolver, Maalca.Application.Services.Payments.PaymentProviderResolver>();
builder.Services.AddScoped<IPriceListService, PriceListService>();
builder.Services.AddScoped<IShippingService, ShippingService>();
builder.Services.AddScoped<ICarrierService, CarrierService>();
builder.Services.AddScoped<ICloverService, CloverService>();
builder.Services.AddScoped<IStoreAccountNotificationService, StoreAccountNotificationService>();
builder.Services.AddScoped<IStoreAccountService, StoreAccountService>();
builder.Services.AddScoped<IQuoteRequestService, QuoteRequestService>();
builder.Services.AddScoped<ICustomerPortalService, CustomerPortalService>();
builder.Services.AddScoped<IDonationService, DonationService>();
builder.Services.AddScoped<IScreenAdService, ScreenAdService>();
builder.Services.AddScoped<IPlatformAddOnService, PlatformAddOnService>();
builder.Services.AddScoped<IQuoteService, QuoteService>();
builder.Services.AddScoped<IPlatformContentService, PlatformContentService>();
builder.Services.AddScoped<IProspectIntakeService, ProspectIntakeService>();
builder.Services.AddScoped<IContractService, ContractService>();
builder.Services.AddScoped<IContainerService, ContainerService>();
builder.Services.AddScoped<IExpenseService, ExpenseService>();
builder.Services.AddScoped<IWaterQualityService, WaterQualityService>();
builder.Services.AddScoped<IServiceLogService, ServiceLogService>();
builder.Services.AddScoped<IRouteTrackingService, RouteTrackingService>();
builder.Services.AddScoped<IOwnerBoardService, OwnerBoardService>();
builder.Services.AddScoped<IReceivablesSettingsService, ReceivablesSettingsService>();
builder.Services.AddScoped<IRouteService, RouteService>();
builder.Services.AddScoped<IDeliveryBillingService, DeliveryBillingService>();
builder.Services.AddScoped<IBillingService, BillingService>();
builder.Services.AddScoped<ICustomerImportService, CustomerImportService>();
builder.Services.AddScoped<IScreenService, ScreenService>();
builder.Services.AddScoped<IScreenDeviceService, ScreenDeviceService>();
// Vigila las TVs y avisa a MaalCa cuando una se cae en horario de atención (ver Workers/ScreenMonitorWorker).
builder.Services.AddHostedService<Maalca.Api.Workers.ScreenMonitorWorker>();
builder.Services.AddScoped<IScreenWallService, ScreenWallService>();
builder.Services.AddScoped<IPublicBookingService, PublicBookingService>();
// Orquestador de agentes: servicios, conectores y worker de la cola (ver Endpoints/AgentEndpoints.cs).
Maalca.Api.Endpoints.AgentEndpoints.AddAgentServices(builder.Services);
Maalca.Api.Endpoints.WorkEndpoints.AddWorkServices(builder.Services);
Maalca.Api.Endpoints.ReaderEndpoints.AddReaderServices(builder.Services);
// Facturación electrónica (e-CF / DGII vía Alanube): proveedor, servicio y worker (ver Endpoints/FiscalEndpoints.cs).
Maalca.Api.Endpoints.FiscalEndpoints.AddFiscalServices(builder.Services);
Maalca.Api.Endpoints.IntegrationEndpoints.AddIntegrationServices(builder.Services);
Maalca.Api.Endpoints.ExternalCheckoutEndpoints.AddExternalCheckoutServices(builder.Services);
// Helpdesk de soporte: tickets, puntos por plan, bandeja de /ops (ver Endpoints/SupportEndpoints.cs).
Maalca.Api.Endpoints.SupportEndpoints.AddSupportServices(builder.Services);
Maalca.Api.Endpoints.ChangeHistoryEndpoints.AddChangeHistoryServices(builder.Services);
Maalca.Api.Endpoints.AffiliateAddOnEndpoints.AddAffiliateAddOnServices(builder.Services);
Maalca.Api.Endpoints.PlatformSettingsEndpoints.AddPlatformSettingsServices(builder.Services);
// Home nueva de maalca.com: contenido de plataforma editable desde /ops/sitio (ver Endpoints/PlatformSiteEndpoints.cs).
Maalca.Api.Endpoints.PlatformSiteEndpoints.AddPlatformSiteServices(builder.Services);
Maalca.Api.Endpoints.PrintSaleEndpoints.AddPrintSaleServices(builder.Services);
Maalca.Api.Endpoints.EmbarquesEndpoints.AddEmbarquesServices(builder.Services);
Maalca.Api.Endpoints.PickupEndpoints.AddPickupServices(builder.Services);

builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();

// Compresión de respuestas (gzip/brotli, viene en el framework — sin dependencias nuevas). El catálogo
// público de una tienda con miles de productos es un JSON de varios MB; comprimido baja ~10x.
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);

// Red de seguridad global contra ciclos de referencia en respuestas JSON. Bug real encontrado:
// GET /api/affiliates/{id}/appointments hace .Include(a => a.Service), y EF Core's change
// tracker auto-completa la navegación inversa Service.Appointments con ese mismo appointment
// (fix-up automático) aunque nunca se pidió explícitamente — eso crea Appointment→Service→
// Appointments[mismo Appointment]→Service→... y el serializador tira una excepción a mitad de
// stream, dejando al cliente con un JSON cortado ("Expected ',' o '}'..."). Pasó en producción
// con el primer afiliado (Pegote) que ya tenía citas reales creadas. IgnoreCycles corta la
// propiedad que cerraría el ciclo en vez de tirar excepción — no afecta ninguna respuesta que
// no tuviera el problema.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});

builder.Services.AddSingleton<SupabaseJwksCache>();
builder.Services.AddSingleton<SupabaseTokenVerifier>();

builder.Services.AddControllers();
// AddJsonProtocol con IgnoreCycles — red de seguridad de fondo: el pipeline HTTP normal ya está
// protegido (ConfigureHttpJsonOptions arriba), pero SignalR trae su propio JsonSerializerOptions
// independiente que por default SÍ tira JsonException ante un ciclo de referencia EF. Bug real
// encontrado en QueueHub (ver comentario en PublicBookingService.CreatePublicQueueEntryAsync) —
// esto evita que la misma clase de bug tumbe silenciosamente un broadcast de OrdersHub/QueueHub
// en el futuro si algún query nuevo deja pasar un ciclo.
builder.Services.AddSignalR().AddJsonProtocol(options =>
{
    options.PayloadSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("MaalCaWeb", policy =>
    {
        var origins = new List<string>
        {
            "http://localhost:3000",
            "http://localhost:3001",
            "https://maalca.com",
            "https://www.maalca.com",
        };
        // Solo el API de staging acepta la web de staging (Railway pone el nombre del entorno). Sin esto el navegador
        // bloquea la cuenta de cliente, el carrito y la cotización en staging.maalca.com.
        if (string.Equals(Environment.GetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME"), "staging", StringComparison.OrdinalIgnoreCase))
            origins.Add("https://staging.maalca.com");
        policy.WithOrigins(origins.ToArray())
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .WithExposedHeaders("X-Onboarding-Required");
    });
});

var app = builder.Build();

// Mapa de impacto obligatorio: toda entidad [Versioned] debe declarar su impacto; si falta, el API no arranca
// (y el CI de arranque en frío queda rojo). Ver Domain/Impact/ImpactRegistry.cs.
Maalca.Domain.Impact.ImpactRegistry.Validate(typeof(Maalca.Domain.Entities.Affiliate).Assembly.GetTypes());

app.UseResponseCompression();

// Soporte intentó un cambio en ROJO: el guardado no ocurrió (lo frenó ChangeHistoryInterceptor). Se marca la
// solicitud como escalada, se avisa al admin y se responde 409 con el detalle.
app.Use(async (ctx, next) =>
{
    try
    {
        await next();
    }
    catch (Maalca.Infrastructure.Data.ChangeHistory.ImpactEscalationException ex)
    {
        if (ctx.Response.HasStarted) throw;
        try
        {
            using var escalationScope = ctx.RequestServices.CreateScope();
            var support = escalationScope.ServiceProvider.GetRequiredService<ISupportService>();
            await support.EscalateAsync(ex.AffiliateId, ex.SupportTicketId, ctx.User.FindFirst("email")?.Value, ex.Details);
        }
        catch (Exception logEx)
        {
            app.Logger.LogWarning(logEx, "[Impact] No se pudo registrar la escalada");
        }
        ctx.Response.StatusCode = StatusCodes.Status409Conflict;
        await ctx.Response.WriteAsJsonAsync(new { error = new { code = "ESCALATED", message = ex.Message + " " + string.Join("; ", ex.Details), details = ex.Details } });
    }
});

// Configure the HTTP request pipeline
app.UseSwagger();
app.UseSwaggerUI();
app.MapGet("/", () => Results.Redirect("/swagger"));

app.UseCors("MaalCaWeb");
app.UseMiddleware<SupabaseAuthMiddleware>();
app.UseMiddleware<ProfileAccessMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<Maalca.Api.Hubs.QueueHub>("/hubs/queue");
app.MapHub<Maalca.Api.Hubs.OrdersHub>("/hubs/orders");

// ============ AUTH ENDPOINTS ============
app.MapPost("/api/auth/login", async (IAuthService authService, LoginRequest request) =>
{
    var result = await authService.LoginAsync(request);
    if (result == null)
        return Results.Unauthorized();
    return Results.Ok(result);
});

app.MapPost("/api/auth/refresh", async (IAuthService authService, RefreshTokenRequest request) =>
{
    var result = await authService.RefreshTokenAsync(request);
    if (result == null)
        return Results.Unauthorized();
    return Results.Ok(result);
});

// ============ AFFILIATE ENDPOINTS ============
app.MapGet("/api/affiliates/{affiliateId:guid}", async (IAffiliateService affiliateService, Guid affiliateId) =>
{
    var result = await affiliateService.GetAffiliateAsync(affiliateId);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    return Results.Ok(result);
});

app.MapGet("/api/me/affiliates", async (HttpContext ctx, IAffiliateMapService mapService, AppDbContext db) =>
{
    var sub = ctx.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    // ClaimPendingInvitesAsync ya corrió en SupabaseAuthMiddleware para este mismo request
    // (tiene que pasar ahí, antes de resolver los claims — ver comentario en ese archivo).
    var maps = await mapService.GetMapsForUserAsync(sub);
    if (maps.Count == 0)
        return Results.Ok(Array.Empty<AffiliateSummaryDto>());

    // IsImpersonation=false — el negocio que un admin de plataforma está soportando temporalmente
    // no debe aparecer en su propio selector de negocios (entra por /space/{slug} directo desde /ops).
    var ownMaps = maps.Where(m => !m.IsImpersonation).ToList();

    var affiliateIds = ownMaps.Select(m => m.AffiliateId).ToList();
    var affiliates = await db.Affiliates
        .Where(a => affiliateIds.Contains(a.Id))
        .ToDictionaryAsync(a => a.Id);

    var result = ownMaps
        .Where(m => affiliates.ContainsKey(m.AffiliateId))
        .Select(m => new AffiliateSummaryDto(
            m.AffiliateId,
            affiliates[m.AffiliateId].Name,
            affiliates[m.AffiliateId].Slug,
            affiliates[m.AffiliateId].BusinessType.ToString(),
            affiliates[m.AffiliateId].Plan.ToString(),
            m.Role.ToString()
        ));

    return Results.Ok(result);
});

app.MapGet("/api/me/admin-status", (HttpContext ctx) =>
{
    var isAdmin = ctx.User.FindFirst("platform_admin")?.Value == "true";
    var role = ctx.User.FindFirst("platform_role")?.Value;
    return Results.Ok(new MyAdminStatusDto(isAdmin, string.IsNullOrEmpty(role) ? null : role));
});

// ============ OPS ENDPOINTS (Fase 60 — panel de operaciones para admins de plataforma) ============
// Todos requieren el claim platform_admin=="true", resuelto en SupabaseAuthMiddleware. No están
// atados a ningún afiliado — son de la plataforma entera, por eso viven fuera de /api/affiliates.

app.MapGet("/api/ops/overview", async (HttpContext ctx, IPlatformAdminService opsService) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await opsService.GetOverviewAsync());
});

// Monitoreo de pantallas — todas las TVs de todos los negocios con su estado (ver ScreenDevice).
app.MapGet("/api/ops/screen-devices", async (HttpContext ctx, IScreenDeviceService devices) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await devices.GetAllAsync());
});

app.MapGet("/api/ops/affiliates", async (HttpContext ctx, IPlatformAdminService opsService) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await opsService.GetAffiliatesAsync());
});

app.MapPatch("/api/ops/affiliates/{affiliateId:guid}", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetAffiliateStatusRequest request) =>
{
    // Publicar/pausar un negocio es una acción destructiva de plataforma — solo Owner, no Support
    // (ver comentario de gating en PlatformAdmin.cs).
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();

    try
    {
        var result = await opsService.SetAffiliateStatusAsync(affiliateId, request.Published, request.Active, request.IsFeatured, request.IsPlatformDemo);
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/plan", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetAffiliatePlanRequest request) =>
{
    // Cambiar el tier de un negocio es una acción financiera — mismo gate que publicar/suspender:
    // solo Owner, no Support.
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();

    try
    {
        var result = await opsService.SetAffiliatePlanAsync(affiliateId, request.Plan);
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("no existe"))
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_PLAN", message = ex.Message } });
    }
});

app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/trial", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetAffiliateTrialRequest request) =>
{
    // Gestionar el trial a mano (casos piloto/existentes) es una acción financiera — mismo gate
    // que plan/publicar/suspender: solo Owner, no Support.
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();

    try
    {
        var result = await opsService.SetAffiliateTrialAsync(affiliateId, request.Action, request.Days);
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("no existe"))
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_ACTION", message = ex.Message } });
    }
});

// ---- Borrado real (hard delete) desde /ops — solo Owner, igual gate que el trial arriba.
// Aparte de los flujos normales de negocio (Anular factura, Cancelar orden/cita), que nunca
// borran nada a propósito — esto es solo para limpiar datos de prueba reales que nunca debieron
// llegar a producción. Confirm:true es una segunda traba, además del gate de rol, para que
// nunca se dispare por un doble-click o un curl copiado sin pensar.

app.MapDelete("/api/ops/affiliates/{affiliateId:guid}/customers/{customerId:guid}", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, Guid customerId, [FromBody] OpsHardDeleteRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    if (!request.Confirm)
        return Results.BadRequest(new { error = new { code = "CONFIRM_REQUIRED", message = "Falta confirmar el borrado." } });

    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    try
    {
        var result = await opsService.DeleteCustomerCascadeAsync(affiliateId, customerId, actorId, actorName);
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

app.MapDelete("/api/ops/affiliates/{affiliateId:guid}/orders/{orderId:guid}", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, Guid orderId, [FromBody] OpsHardDeleteRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    if (!request.Confirm)
        return Results.BadRequest(new { error = new { code = "CONFIRM_REQUIRED", message = "Falta confirmar el borrado." } });

    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    var ok = await opsService.DeleteOrderAsync(affiliateId, orderId, actorId, actorName);
    return ok ? Results.NoContent() : Results.NotFound();
});

app.MapDelete("/api/ops/affiliates/{affiliateId:guid}/appointments/{appointmentId:guid}", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, Guid appointmentId, [FromBody] OpsHardDeleteRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    if (!request.Confirm)
        return Results.BadRequest(new { error = new { code = "CONFIRM_REQUIRED", message = "Falta confirmar el borrado." } });

    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    var ok = await opsService.DeleteAppointmentAsync(affiliateId, appointmentId, actorId, actorName);
    return ok ? Results.NoContent() : Results.NotFound();
});

app.MapDelete("/api/ops/affiliates/{affiliateId:guid}/invoices/{invoiceId:guid}", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, Guid invoiceId, [FromBody] OpsHardDeleteRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    if (!request.Confirm)
        return Results.BadRequest(new { error = new { code = "CONFIRM_REQUIRED", message = "Falta confirmar el borrado." } });

    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    var ok = await opsService.DeleteInvoiceHardAsync(affiliateId, invoiceId, actorId, actorName);
    return ok ? Results.NoContent() : Results.NotFound();
});

app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/business-type", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetAffiliateBusinessTypeRequest request) =>
{
    // Cambiar el rubro cambia qué plantilla pública se renderiza — mismo gate que
    // publicar/suspender y plan: solo Owner.
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();

    try
    {
        var result = await opsService.SetAffiliateBusinessTypeAsync(affiliateId, request.BusinessType);
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("no existe"))
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_BUSINESS_TYPE", message = ex.Message } });
    }
});

// Control de módulos por afiliado (MaalCa converge lo que da el plan + overrides manuales) —
// no es tan destructivo como publicar/suspender, así que cualquier admin de plataforma puede
// tocarlo (no solo Owner), igual que las lecturas de overview/affiliates.
app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/modules", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetAffiliateModulesRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();

    try
    {
        var result = await opsService.SetAffiliateModulesAsync(affiliateId, request.Modules);
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// ============ MÓDULOS POR PLAN ============
// Catálogo único (ModuleCatalog) con el plan mínimo vigente — la web lo usa en /ops/modulos.
app.MapGet("/api/modules/catalog", async (AppDbContext db) =>
{
    var rules = await ModuleAccess.GetRulesAsync(db);
    return Results.Ok(ModuleCatalog.Modules.Select(m => new
    {
        token = m.Token,
        es = m.Es,
        en = m.En,
        descEs = m.DescEs,
        descEn = m.DescEn,
        businessTypes = m.BusinessTypes,
        excludeBusinessTypes = m.ExcludeBusinessTypes,
        minTier = rules.GetValueOrDefault(m.Token, m.DefaultMinTier).ToString(),
        // Con valor: se abre con ese complemento (o cortesía), no con el plan; minTier no aplica.
        requiredAddOn = m.RequiredAddOnKey,
    }));
})
.AllowAnonymous();

app.MapPut("/api/ops/module-rules/{token}", async (HttpContext ctx, IPlatformAdminService opsService, string token, SetModuleRuleRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        await opsService.SetModuleRuleAsync(token, request.MinTier, ctx.User.FindFirst("email")?.Value);
        return Results.NoContent();
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/modules-cortesia", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetAffiliateCortesiaRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        return Results.Ok(await opsService.SetAffiliateCortesiaAsync(affiliateId, request.Modules));
    }
    catch (InvalidOperationException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// Exoneración de cobro (ver BillingExemptReason). Acción financiera: solo Owner, como cambiar el plan.
app.MapPut("/api/ops/affiliates/{affiliateId:guid}/billing-exempt", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetBillingExemptRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    try
    {
        return Results.Ok(await opsService.SetBillingExemptAsync(affiliateId, request.Reason, request.Plan, request.Note));
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "HAS_SUBSCRIPTION", message = ex.Message } });
    }
});

app.MapDelete("/api/ops/affiliates/{affiliateId:guid}/billing-exempt", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    try
    {
        return Results.Ok(await opsService.ClearBillingExemptAsync(affiliateId));
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// Modo "Solo pantallas" de un negocio (sin setup al pagar). Cualquier admin, como los módulos.
app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/screens-only", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, SetScreensOnlyRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        return Results.Ok(await opsService.SetAffiliateScreensOnlyAsync(affiliateId, request.ScreensOnly));
    }
    catch (InvalidOperationException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// Crea un afiliado de prueba sin dueño, para que el equipo de MaalCa lo configure y lo envíe
// a un cliente prospecto. No pasa por OnboardAsync (que ata el Affiliate al usuario autenticado
// como Owner) — usa CreateTrialAsync, que corre la misma validación/seed de catálogo demo pero
// no crea ningún UserAffiliateMap. El admin lo configura vía impersonación (ya funciona sin
// owner) y, si el cliente lo quiere, se le invita como Owner desde /space/{slug}/equipo.
app.MapPost("/api/ops/affiliates/trial", async (HttpContext ctx, IOnboardingService onboardingService, OnboardingRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();

    try
    {
        var result = await onboardingService.CreateTrialAsync(request);
        return Results.Created($"/api/public/affiliates/{result.Slug}", result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPost("/api/ops/impersonate/{affiliateId:guid}", async (HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, Guid? ticketId) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    var sub = ctx.User.FindFirst("sub")?.Value;
    var email = ctx.User.FindFirst("email")?.Value ?? "";
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    try
    {
        var session = await opsService.StartImpersonationAsync(sub, email, affiliateId, ticketId);
        return Results.Ok(session);
    }
    catch (InvalidOperationException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

app.MapDelete("/api/ops/impersonate", async (HttpContext ctx, IPlatformAdminService opsService) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    var sub = ctx.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    await opsService.EndImpersonationAsync(sub);
    return Results.NoContent();
});

// ---- Equipo interno de plataforma (Fase 82/83) — separado del equipo por-afiliado. Solo Owner
// puede invitar/cambiar rol/quitar; Support solo puede ver quién es parte del equipo. ----

app.MapGet("/api/ops/team", async (HttpContext ctx, IPlatformAdminService opsService) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await opsService.GetPlatformTeamAsync());
});

app.MapPost("/api/ops/team", async (HttpContext ctx, IPlatformAdminService opsService, InvitePlatformAdminRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    if (!Enum.TryParse<PlatformAdminRole>(request.Role, out var role))
        return Results.BadRequest(new { error = new { code = "INVALID_ROLE", message = "Rol inválido." } });

    try
    {
        var member = await opsService.InvitePlatformAdminAsync(request.Email, role);
        return Results.Ok(member);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

app.MapPatch("/api/ops/team/{platformAdminId:guid}", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid platformAdminId, UpdatePlatformAdminRoleRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();
    if (!Enum.TryParse<PlatformAdminRole>(request.Role, out var role))
        return Results.BadRequest(new { error = new { code = "INVALID_ROLE", message = "Rol inválido." } });

    try
    {
        var member = await opsService.UpdatePlatformAdminRoleAsync(platformAdminId, role);
        return Results.Ok(member);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

app.MapDelete("/api/ops/team/{platformAdminId:guid}", async (HttpContext ctx, IPlatformAdminService opsService, Guid platformAdminId) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Forbid();

    try
    {
        await opsService.RemovePlatformAdminAsync(platformAdminId);
        return Results.NoContent();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

// ---- Notas CRM internas por afiliado (Fase 84) — visibles solo en /ops, cualquier admin
// (Owner o Support) puede leer y escribir; no son una acción destructiva. ----

app.MapGet("/api/ops/affiliates/{affiliateId:guid}/notes", async (HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await opsService.GetAffiliateNotesAsync(affiliateId));
});

app.MapPost("/api/ops/affiliates/{affiliateId:guid}/notes", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid affiliateId, CreateAffiliateNoteRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Text))
        return Results.BadRequest(new { error = new { code = "EMPTY_TEXT", message = "La nota no puede estar vacía." } });

    var email = ctx.User.FindFirst("email")?.Value ?? "";
    var note = await opsService.AddAffiliateNoteAsync(affiliateId, email, request.Text);
    return Results.Ok(note);
});

// ============ COLLABORATOR ENDPOINTS (Fase 8 — dashboard multiusuario con roles) ============
// Solo Owner puede administrar el equipo. Exclusivo de plan Emprendedor — un negocio Gratis no
// puede sumar usuarios adicionales (mismo criterio que el resto de features de ese plan).
// Nota: se llama "collaborators" (no "team") porque "/team" ya existe más abajo para el
// concepto de staff/empleados del negocio (ITeamService) — son cosas distintas.

app.MapGet("/api/affiliates/{id:guid}/collaborators", async (
    HttpContext ctx, IAffiliateMapService mapService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value != "Owner")
        return Results.Forbid();

    var team = await mapService.GetTeamAsync(id);
    var result = team.Select(m => new TeamMemberDto(
        m.Id, m.Email, m.Role.ToString(), string.IsNullOrEmpty(m.SupabaseUserId), m.CreatedAt, m.TeamMemberId, m.Profile));
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{id:guid}/collaborators", async (
    HttpContext ctx, IAffiliateMapService mapService, AppDbContext db, Guid id, InviteTeamMemberRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value != "Owner")
        return Results.Forbid();

    var affiliate = await db.Affiliates.FindAsync(id);
    if (affiliate is null) return Results.NotFound();
    if (affiliate.Plan == Plan.Free)
        return Results.BadRequest(new { error = new { code = "PLAN_REQUIRED", message = "Invitar usuarios es parte del plan Emprendedor." } });

    if (string.IsNullOrWhiteSpace(request.Email) || !Enum.TryParse<AffiliateRole>(request.Role, ignoreCase: true, out var role))
        return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "Correo o rol inválido." } });

    var profile = AccessProfiles.Normalize(request.Profile);
    if (profile is not null && !AccessProfiles.IsKnown(profile))
        return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "Perfil de acceso inválido." } });
    if (role == AffiliateRole.Owner) profile = null;

    try
    {
        var map = await mapService.InviteAsync(id, request.Email, role, request.TeamMemberId, profile);
        return Results.Created($"/api/affiliates/{id}/collaborators/{map.Id}",
            new TeamMemberDto(map.Id, map.Email, map.Role.ToString(), Pending: true, map.CreatedAt, map.TeamMemberId, map.Profile));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "ALREADY_INVITED", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id:guid}/collaborators/{mapId:guid}", async (
    HttpContext ctx, IAffiliateMapService mapService, Guid id, Guid mapId, UpdateTeamMemberRoleRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value != "Owner")
        return Results.Forbid();

    if (!Enum.TryParse<AffiliateRole>(request.Role, ignoreCase: true, out var role))
        return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "Rol inválido." } });

    var patchProfile = request.Profile is null ? null : AccessProfiles.Normalize(request.Profile) ?? string.Empty;
    if (patchProfile is { Length: > 0 } && !AccessProfiles.IsKnown(patchProfile))
        return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "Perfil de acceso inválido." } });

    try
    {
        var map = await mapService.UpdateRoleAsync(id, mapId, role, patchProfile);
        if (map is null) return Results.NotFound();
        return Results.Ok(new TeamMemberDto(map.Id, map.Email, map.Role.ToString(), string.IsNullOrEmpty(map.SupabaseUserId), map.CreatedAt, map.TeamMemberId, map.Profile));
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "LAST_OWNER", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id:guid}/collaborators/{mapId:guid}", async (
    HttpContext ctx, IAffiliateMapService mapService, Guid id, Guid mapId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value != "Owner")
        return Results.Forbid();

    try
    {
        var removed = await mapService.RemoveAsync(id, mapId);
        return removed ? Results.NoContent() : Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "LAST_OWNER", message = ex.Message } });
    }
});

// ============ CUSTOMER ENDPOINTS (mismo gating que /team — legacy sin chequeo de
// pertenencia; lectura requiere ser el afiliado activo, escritura además excluye Staff) ============
app.MapGet("/api/affiliates/{affiliateId:guid}/customers", async (HttpContext ctx, ICustomerService customerService, Guid affiliateId, int page = 1, int limit = 20, string? search = null, string? status = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await customerService.GetCustomersAsync(affiliateId, page, limit, search, status);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/customers/{id:guid}", async (HttpContext ctx, ICustomerService customerService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await customerService.GetCustomerAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/customers", async (HttpContext ctx, ICustomerService customerService, AppDbContext db, Guid affiliateId, Customer customer) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    // Empleado básico no crea clientes; la cajera sí (su perfil lo permite: lee y crea clientes).
    if (IsStaff(ctx) && ctx.User.FindFirst("profile")?.Value != AccessProfiles.Cashier)
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(customer.Name))
        return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "El nombre es obligatorio." } });
    // Negocios tipo tienda (reparto a domicilio): sin correo no hay acceso al portal y sin dirección no hay ruta.
    var affiliateType = await db.Affiliates.Where(a => a.Id == affiliateId).Select(a => a.BusinessType).FirstOrDefaultAsync();
    if (affiliateType == BusinessType.Retail)
    {
        if (string.IsNullOrWhiteSpace(customer.Email) || !customer.Email.Contains('@'))
            return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "El correo es obligatorio." } });
        if (string.IsNullOrWhiteSpace(customer.Address))
            return Results.BadRequest(new { error = new { code = "INVALID_REQUEST", message = "La dirección es obligatoria." } });
    }
    // Correo en minúsculas (el portal enlaza la cuenta con su ficha por llave, StoreCustomer.CustomerId).
    if (!string.IsNullOrWhiteSpace(customer.Email)) customer.Email = customer.Email.Trim().ToLowerInvariant();
    if (!string.IsNullOrWhiteSpace(customer.Address)) customer.Address = customer.Address.Trim();
    var result = await customerService.CreateCustomerAsync(affiliateId, customer);
    return Results.Created($"/api/affiliates/{affiliateId}/customers/{result.Id}", result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/customers/{id:guid}", async (HttpContext ctx, ICustomerService customerService, Guid affiliateId, Guid id, Customer customer) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await customerService.UpdateCustomerAsync(affiliateId, id, customer);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/customers/{id:guid}", async (HttpContext ctx, ICustomerService customerService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await customerService.DeleteCustomerAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// Posible duplicado (fichas nuevas que no se funden solas por correo o teléfono): el dueño las une o las separa.
app.MapPost("/api/affiliates/{affiliateId:guid}/customers/{id:guid}/merge", async (HttpContext ctx, ICustomerDuplicateService svc, Guid affiliateId, Guid id, MergeCustomersRequest request) =>
{
    if (!IsActiveAffiliate(ctx, affiliateId) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var target = await svc.MergeAsync(affiliateId, id, request.TargetId);
        return target is null ? Results.NotFound() : Results.Ok(target);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NOT_MERGEABLE", message = ex.Message } });
    }
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/customers/{id:guid}/not-duplicate", async (HttpContext ctx, ICustomerDuplicateService svc, Guid affiliateId, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, affiliateId) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DismissAsync(affiliateId, id) ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization();

// Tarea #249 — historial real de un cliente para la pantalla /space/{slug}/clientes: junta
// Appointments/Invoices (vínculo desde siempre) + QueueEntries/TableReservations/Proposals
// (vínculo agregado en la tarea #244). Proyectado a DTO anónimo — mismo criterio que el resto
// del archivo, nunca cargar la entidad completa con sus navegaciones.
app.MapGet("/api/affiliates/{affiliateId:guid}/customers/{id:guid}/history", async (HttpContext ctx, AppDbContext db, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();

    var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.AffiliateId == affiliateId);
    if (customer is null) return Results.NotFound();

    var appointments = await db.Appointments.AsNoTracking()
        .Where(a => a.AffiliateId == affiliateId && a.CustomerId == id)
        .Include(a => a.Service).Include(a => a.AssignedTo)
        .OrderByDescending(a => a.Date).ThenByDescending(a => a.Time)
        .Select(a => new { a.Id, a.Date, a.Time, a.Status, serviceName = a.Service != null ? a.Service.Name : null, staffName = a.AssignedTo != null ? a.AssignedTo.Name : null })
        .ToListAsync();

    var invoices = await db.Invoices.AsNoTracking()
        .Where(i => i.AffiliateId == affiliateId && i.CustomerId == id)
        .OrderByDescending(i => i.IssueDate)
        .Select(i => new { i.Id, i.InvoiceNumber, i.Total, i.Status, i.IssueDate })
        .ToListAsync();

    var reservations = await db.TableReservations.AsNoTracking()
        .Where(r => r.AffiliateId == affiliateId && r.CustomerId == id)
        .OrderByDescending(r => r.Date)
        .Select(r => new { r.Id, r.Date, r.Time, r.PartySize, r.Status })
        .ToListAsync();

    var queueVisits = await db.QueueEntries.AsNoTracking()
        .Where(q => q.AffiliateId == affiliateId && q.CustomerId == id)
        .OrderByDescending(q => q.CreatedAt)
        .Select(q => new { q.Id, q.CreatedAt, q.Status, q.Channel })
        .ToListAsync();

    var proposals = await db.Proposals.AsNoTracking()
        .Where(p => p.AffiliateId == affiliateId && p.CustomerId == id)
        .OrderByDescending(p => p.CreatedAt)
        .Select(p => new { p.Id, p.Title, p.Amount, p.Currency, p.Status })
        .ToListAsync();

    // Pedidos del storefront enlazados a este cliente (por teléfono/correo al crearlos o al pagar).
    var orders = await db.Orders.AsNoTracking()
        .Where(o => o.AffiliateId == affiliateId && o.CustomerId == id)
        .OrderByDescending(o => o.CreatedAt)
        .Select(o => new { o.Id, o.Total, Status = o.Status.ToString(), o.CreatedAt, o.TableNumber, o.Channel, o.PaymentMethod, o.CollectedAt })
        .ToListAsync();

    return Results.Ok(new { customer, appointments, invoices, reservations, queueVisits, proposals, orders });
});

// ============ APPOINTMENT ENDPOINTS (dashboard — agenda manual del negocio; el flujo de
// reserva público, cuando exista, va a ser un endpoint /api/public/... aparte, no este) ============
app.MapGet("/api/affiliates/{affiliateId:guid}/appointments", async (HttpContext ctx, IAppointmentService appointmentService, Guid affiliateId, DateTime? date = null, string? status = null, int page = 1) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await appointmentService.GetAppointmentsAsync(affiliateId, date, status, page);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/appointments/{id:guid}", async (HttpContext ctx, IAppointmentService appointmentService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await appointmentService.GetAppointmentAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/appointments", async (HttpContext ctx, IAppointmentService appointmentService, Guid affiliateId, Appointment appointment) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await appointmentService.CreateAppointmentAsync(affiliateId, appointment);
        return Results.Created($"/api/affiliates/{affiliateId}/appointments/{result.Id}", result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } });
    }
});

app.MapPut("/api/affiliates/{affiliateId:guid}/appointments/{id:guid}", async (HttpContext ctx, IAppointmentService appointmentService, Guid affiliateId, Guid id, Appointment appointment) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await appointmentService.UpdateAppointmentAsync(affiliateId, id, appointment);
        if (result == null)
            return Results.NotFound();
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
});

app.MapPatch("/api/affiliates/{affiliateId:guid}/appointments/{id:guid}", async (HttpContext ctx, IAppointmentService appointmentService, Guid affiliateId, Guid id, string status) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    // Staff sí puede mover el estado (Confirmada/Completada/No-show) — es su trabajo del día a
    // día — pero no crear/editar/borrar citas completas.
    var result = await appointmentService.UpdateAppointmentStatusAsync(affiliateId, id, status);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/appointments/{id:guid}", async (HttpContext ctx, IAppointmentService appointmentService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await appointmentService.DeleteAppointmentAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// ============ INTERNAL: RECORDATORIOS DE CITAS (task #193) ============
// Server-to-server, dirección inversa a OrderNotificationService (acá maalca-web LLAMA a
// maalca-api, no al revés) — mismo secreto compartido (INTERNAL_NOTIFICATIONS_SECRET) porque
// ambos procesos ya confían en él para el flujo de Order. maalca-web (cron) pide qué citas
// necesitan recordatorio, manda el correo con Resend (misma infraestructura que ya usa para
// Orders/invites), y confirma acá para no volver a mandarlo en el próximo barrido.
bool ValidInternalSecret(HttpContext ctx)
{
    var configured = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
    if (string.IsNullOrWhiteSpace(configured)) return false;
    var provided = ctx.Request.Headers["X-Internal-Secret"].ToString();
    return provided == configured;
}

// ============ INTERNAL: EVENTOS DE CORREO (Resend webhook) ============
// maalca-web recibe el webhook de Resend, verifica la firma Svix y reenvía el evento acá.
app.MapPost("/api/internal/email-events", async (HttpContext ctx, AppDbContext db, EmailEventIn body) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(body.SvixId) || string.IsNullOrWhiteSpace(body.EventType))
        return Results.BadRequest(new { error = new { code = "VALIDATION", message = "SvixId y EventType son requeridos" } });

    if (await db.EmailEvents.AnyAsync(e => e.SvixId == body.SvixId)) return Results.Ok(new { duplicate = true });

    db.EmailEvents.Add(new EmailEvent
    {
        SvixId = body.SvixId,
        EventType = body.EventType,
        ResendEmailId = body.ResendEmailId,
        ToEmail = body.ToEmail,
        Subject = body.Subject,
        ClickedUrl = body.ClickedUrl,
        OccurredAt = (body.OccurredAt ?? DateTime.UtcNow).ToUniversalTime()
    });
    await db.SaveChangesAsync();
    return Results.Ok(new { duplicate = false });
});

app.MapGet("/api/internal/email-events", async (HttpContext ctx, AppDbContext db, string? to, string? type, int take = 100) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();
    var q = db.EmailEvents.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(to)) q = q.Where(e => e.ToEmail == to);
    if (!string.IsNullOrWhiteSpace(type)) q = q.Where(e => e.EventType == type);
    var rows = await q.OrderByDescending(e => e.OccurredAt).Take(Math.Clamp(take, 1, 500))
        .Select(e => new { e.EventType, e.ToEmail, e.Subject, e.ClickedUrl, e.OccurredAt, e.ResendEmailId })
        .ToListAsync();
    return Results.Ok(rows);
});

app.MapGet("/api/internal/appointments/due-reminders", async (HttpContext ctx, AppDbContext db, int withinMinutes = 180) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var now = DateTime.UtcNow;
    var horizon = now.AddMinutes(Math.Clamp(withinMinutes, 5, 1440));
    var today = now.Date;

    // Se trae el universo de "hoy, no recordada, no cancelada, con email" y se filtra por hora
    // en memoria — Time es un string "HH:mm" (ver Appointment.cs), no se puede comparar en SQL
    // sin parsear, y el volumen por afiliado/día es chico.
    var candidates = await db.Appointments
        .AsNoTracking()
        .Where(a =>
            a.Date.Date == today &&
            a.ReminderSentAt == null &&
            a.Status != "Cancelled" && a.Status != "Completed" && a.Status != "NoShow")
        .Include(a => a.Affiliate)
        .Include(a => a.Customer)
        .Include(a => a.Service)
        .Include(a => a.AssignedTo)
        .ToListAsync();

    var due = candidates
        .Where(a => !string.IsNullOrWhiteSpace(a.Customer?.Email))
        .Select(a =>
        {
            var parts = a.Time.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m))
                return (appt: a, when: (DateTime?)null);
            var when = DateTime.SpecifyKind(a.Date.Date, DateTimeKind.Utc).AddHours(h).AddMinutes(m);
            return (appt: a, when: (DateTime?)when);
        })
        .Where(x => x.when.HasValue && x.when.Value > now && x.when.Value <= horizon)
        .Select(x => new
        {
            id = x.appt.Id,
            affiliateName = x.appt.Affiliate?.Name ?? "",
            affiliateSlug = x.appt.Affiliate?.Slug ?? "",
            customerName = x.appt.Customer?.Name ?? "",
            customerEmail = x.appt.Customer?.Email,
            serviceName = x.appt.Service?.Name ?? "",
            date = x.appt.Date,
            time = x.appt.Time,
            staffName = x.appt.AssignedTo?.Name,
            token = x.appt.Token,
            // Marca del negocio para que el recordatorio salga con su logo/color (como la confirmación).
            logoUrl = string.IsNullOrWhiteSpace(x.appt.Affiliate?.LogoUrl) ? x.appt.Affiliate?.Logo : x.appt.Affiliate?.LogoUrl,
            brandColor = x.appt.Affiliate?.PrimaryColor,
            // Cita virtual: el recordatorio lleva el boton para entrar (antes solo la confirmacion).
            isVirtual = x.appt.IsVirtual,
            zoomLink = x.appt.IsVirtual ? x.appt.Affiliate?.ZoomLink : null,
        })
        .ToList();

    return Results.Ok(due);
});

app.MapPost("/api/internal/appointments/{id:guid}/mark-reminded", async (HttpContext ctx, AppDbContext db, Guid id) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var appt = await db.Appointments.FirstOrDefaultAsync(a => a.Id == id);
    if (appt is null) return Results.NotFound();
    appt.ReminderSentAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.NoContent();
});


// Recordatorio de propuesta sin firmar (backlog documentos/correos, 2026-09-29) — mismo patrón
// que appointments/due-reminders arriba: maalca-web (cron) pide qué propuestas necesitan
// recordatorio, manda el correo con Resend, y confirma acá para no repetir en el próximo barrido.
app.MapGet("/api/internal/proposals/due-reminders", async (HttpContext ctx, AppDbContext db, int minDaysSinceSent = 3) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var now = DateTime.UtcNow;
    var cutoff = now.AddDays(-Math.Clamp(minDaysSinceSent, 1, 30));

    var due = await db.Proposals
        .AsNoTracking()
        .Where(p =>
            p.Status == "Sent" &&
            p.ReminderSentAt == null &&
            p.SentAt != null && p.SentAt <= cutoff &&
            (p.ExpiresAt == null || p.ExpiresAt > now) &&
            p.CustomerEmail != null && p.CustomerEmail != "")
        .Include(p => p.Affiliate)
        .Select(p => new
        {
            id = p.Id,
            customerEmail = p.CustomerEmail,
            customerName = p.CustomerName,
            businessName = p.Affiliate != null ? p.Affiliate.Name : "",
            title = p.Title,
            amount = p.Amount,
            currency = p.Currency,
            expiresAt = p.ExpiresAt,
            token = p.Token,
            logoUrl = p.Affiliate != null ? (p.Affiliate.LogoUrl != null && p.Affiliate.LogoUrl != "" ? p.Affiliate.LogoUrl : p.Affiliate.Logo) : null,
            brandColor = p.Affiliate != null ? p.Affiliate.PrimaryColor : null,
        })
        .ToListAsync();

    return Results.Ok(due);
});

app.MapPost("/api/internal/proposals/{id:guid}/mark-reminded", async (HttpContext ctx, AppDbContext db, Guid id) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var proposal = await db.Proposals.FirstOrDefaultAsync(p => p.Id == id);
    if (proposal is null) return Results.NotFound();
    proposal.ReminderSentAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Recordatorio de factura por vencer/vencida (backlog documentos/correos, 2026-09-29) — mismo
// patrón. daysBeforeDue controla qué tan cerca del vencimiento empieza a avisar; una factura ya
// vencida (dueDate en el pasado) siempre entra, sin importar el parámetro.
app.MapGet("/api/internal/invoices/due-reminders", async (HttpContext ctx, AppDbContext db, int daysBeforeDue = 3) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var now = DateTime.UtcNow;
    var horizon = now.AddDays(Math.Clamp(daysBeforeDue, 1, 30));

    var due = await db.Invoices
        .AsNoTracking()
        .Where(i =>
            (i.Status == "Pending" || i.Status == "Overdue") &&
            i.ReminderSentAt == null &&
            i.DueDate != null && i.DueDate <= horizon)
        .Include(i => i.Affiliate)
        .Include(i => i.Customer)
        .Where(i => i.Customer != null && i.Customer.Email != null && i.Customer.Email != "")
        .Select(i => new
        {
            id = i.Id,
            affiliateId = i.AffiliateId,
            customerId = i.CustomerId,
            customerEmail = i.Customer!.Email,
            customerName = i.Customer!.Name,
            businessName = i.Affiliate != null ? i.Affiliate.Name : "",
            invoiceNumber = i.InvoiceNumber,
            total = i.Total,
            currency = i.Affiliate != null && i.Affiliate.Currency != null && i.Affiliate.Currency != "" ? i.Affiliate.Currency : "USD",
            dueDate = i.DueDate,
            isOverdue = i.DueDate < now,
            logoUrl = i.Affiliate != null ? (i.Affiliate.LogoUrl != null && i.Affiliate.LogoUrl != "" ? i.Affiliate.LogoUrl : i.Affiliate.Logo) : null,
            brandColor = i.Affiliate != null ? i.Affiliate.PrimaryColor : null,
        })
        .ToListAsync();

    // Solo se avisa lo que el cliente realmente debe: una factura "Pendiente" cubierta por crédito a cuenta (pagos sin factura
    // o sobrantes) no tiene saldo abierto y no recibe recordatorio. El monto del correo es el saldo abierto, no el total.
    var openByInvoice = new Dictionary<Guid, decimal>();
    foreach (var g in due.GroupBy(d => new { d.affiliateId, d.customerId }))
    {
        var invs = await db.Invoices.AsNoTracking()
            .Where(i => i.AffiliateId == g.Key.affiliateId && i.CustomerId == g.Key.customerId && i.VoidedAt == null)
            .Select(i => new BillingInvoice(i.Id, i.InvoiceNumber, i.Total, i.Status, i.IssueDate, i.DueDate, i.PaidDate, i.CreatedAt))
            .ToListAsync();
        var pays = await db.Payments.AsNoTracking()
            .Where(p => p.AffiliateId == g.Key.affiliateId && p.CustomerId == g.Key.customerId)
            .Select(p => new BillingPayment(p.Id, p.InvoiceId, p.Amount, p.PaidAt, p.Method, p.Notes))
            .ToListAsync();
        foreach (var o in BillingCalculator.Compute(invs, pays, now).OpenInvoices)
            openByInvoice[o.InvoiceId] = o.Open;
    }

    var result = due
        .Where(d => openByInvoice.ContainsKey(d.id))
        .Select(d => new
        {
            d.id, d.customerEmail, d.customerName, d.businessName, d.invoiceNumber,
            total = openByInvoice[d.id],
            d.currency, d.dueDate, d.isOverdue, d.logoUrl, d.brandColor,
        })
        .ToList();

    return Results.Ok(result);
});

app.MapPost("/api/internal/invoices/{id:guid}/mark-reminded", async (HttpContext ctx, AppDbContext db, Guid id) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == id);
    if (invoice is null) return Results.NotFound();
    invoice.ReminderSentAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.NoContent();
});


// Digest semanal a afiliados (backlog documentos/correos, 2026-09-29, tarea #4 cierre) — corre
// vía Vercel Cron (/api/cron/affiliate-digest, lunes) y le pide a maalca-api un resumen de la
// semana anterior por afiliado: ingresos cobrados, propuestas enviadas/aceptadas, clientes
// nuevos. Genérico entre tipos de negocio a propósito (no incluye citas/pedidos, que varían
// según el tipo) -- ver docs/audits/business-type-flows-audit.md. Se manda siempre, incluso sin
// actividad, para construir el hábito semanal; solo a afiliados activos con ContactEmail.
app.MapGet("/api/internal/affiliates/weekly-digest", async (HttpContext ctx, AppDbContext db) =>
{
    if (!ValidInternalSecret(ctx)) return Results.Unauthorized();

    var now = DateTime.UtcNow;
    var weekStart = now.Date.AddDays(-7);

    var affiliates = await db.Affiliates
        .AsNoTracking()
        .Where(a => a.IsActive && a.ContactEmail != null && a.ContactEmail != "")
        .Select(a => new { a.Id, a.Name, a.Slug, a.ContactEmail, a.Currency })
        .ToListAsync();

    if (affiliates.Count == 0) return Results.Ok(new List<object>());

    var affiliateIds = affiliates.Select(a => a.Id).ToHashSet();

    var revenueByAffiliate = await db.Invoices
        .AsNoTracking()
        .Where(i => affiliateIds.Contains(i.AffiliateId) && i.Status == "Paid" && i.PaidDate != null && i.PaidDate >= weekStart)
        .GroupBy(i => i.AffiliateId)
        .Select(g => new { AffiliateId = g.Key, Revenue = g.Sum(x => x.Total), Count = g.Count() })
        .ToDictionaryAsync(g => g.AffiliateId, g => (g.Revenue, g.Count));

    var proposalsSentByAffiliate = await db.Proposals
        .AsNoTracking()
        .Where(p => affiliateIds.Contains(p.AffiliateId) && p.SentAt != null && p.SentAt >= weekStart)
        .GroupBy(p => p.AffiliateId)
        .Select(g => new { AffiliateId = g.Key, Count = g.Count() })
        .ToDictionaryAsync(g => g.AffiliateId, g => g.Count);

    var proposalsAcceptedByAffiliate = await db.Proposals
        .AsNoTracking()
        .Where(p => affiliateIds.Contains(p.AffiliateId) && p.AcceptedAt != null && p.AcceptedAt >= weekStart)
        .GroupBy(p => p.AffiliateId)
        .Select(g => new { AffiliateId = g.Key, Count = g.Count() })
        .ToDictionaryAsync(g => g.AffiliateId, g => g.Count);

    var newCustomersByAffiliate = await db.Customers
        .AsNoTracking()
        .Where(c => affiliateIds.Contains(c.AffiliateId) && c.CreatedAt >= weekStart)
        .GroupBy(c => c.AffiliateId)
        .Select(g => new { AffiliateId = g.Key, Count = g.Count() })
        .ToDictionaryAsync(g => g.AffiliateId, g => g.Count);

    var result = affiliates.Select(a =>
    {
        var (revenue, invoicesPaidCount) = revenueByAffiliate.TryGetValue(a.Id, out var r) ? r : (0m, 0);
        return new
        {
            businessEmail = a.ContactEmail,
            businessName = a.Name,
            slug = a.Slug,
            currency = string.IsNullOrWhiteSpace(a.Currency) ? "USD" : a.Currency.ToUpperInvariant(),
            revenueThisWeek = revenue,
            invoicesPaidCount,
            proposalsSentCount = proposalsSentByAffiliate.GetValueOrDefault(a.Id, 0),
            proposalsAcceptedCount = proposalsAcceptedByAffiliate.GetValueOrDefault(a.Id, 0),
            newCustomersCount = newCustomersByAffiliate.GetValueOrDefault(a.Id, 0),
        };
    }).ToList();

    return Results.Ok(result);
});

// ============ TIME BLOCK ENDPOINTS (Agenda — bloqueo de horario, task #192) ============
app.MapGet("/api/affiliates/{affiliateId:guid}/time-blocks", async (HttpContext ctx, ITimeBlockService timeBlockService, Guid affiliateId, DateTime? from = null, DateTime? to = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await timeBlockService.GetTimeBlocksAsync(affiliateId, from, to);
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/time-blocks", async (HttpContext ctx, ITimeBlockService timeBlockService, Guid affiliateId, TimeBlock block) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(block.StartTime) || string.IsNullOrWhiteSpace(block.EndTime))
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = "StartTime/EndTime son requeridos." } });
    var result = await timeBlockService.CreateTimeBlockAsync(affiliateId, block);
    return Results.Created($"/api/affiliates/{affiliateId}/time-blocks/{result.Id}", result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/time-blocks/{id:guid}", async (HttpContext ctx, ITimeBlockService timeBlockService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await timeBlockService.DeleteTimeBlockAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// ============ PROPOSAL ENDPOINTS (Servicios/Profesional — task #194) ============
app.MapGet("/api/affiliates/{affiliateId:guid}/proposals", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await proposalService.GetProposalsAsync(affiliateId);
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/proposals", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId, Proposal proposal) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(proposal.CustomerName) || string.IsNullOrWhiteSpace(proposal.Title))
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = "Cliente y título son requeridos." } });
    try
    {
        var result = await proposalService.CreateProposalAsync(affiliateId, proposal);
        return Results.Created($"/api/affiliates/{affiliateId}/proposals/{result.Id}", result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapGet("/api/affiliates/{affiliateId:guid}/proposals/{id:guid}", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await proposalService.GetProposalAsync(affiliateId, id);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// Editar una cotización en borrador (cliente, líneas, vigencia). Enviada o aceptada ya no cambia.
app.MapPut("/api/affiliates/{affiliateId:guid}/proposals/{id:guid}", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId, Guid id, Proposal proposal) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await proposalService.UpdateProposalAsync(affiliateId, id, proposal);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NOT_EDITABLE", message = ex.Message } });
    }
});

// Cotización aceptada → pedido pendiente (idempotente: si ya existe, devuelve ese).
app.MapPost("/api/affiliates/{affiliateId:guid}/proposals/{id:guid}/convert-to-order", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var order = await proposalService.ConvertToOrderAsync(affiliateId, id);
        return order is null ? Results.NotFound() : Results.Ok(new { orderId = order.Id, status = order.Status.ToString(), total = order.Total });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NOT_CONVERTIBLE", message = ex.Message } });
    }
});

app.MapPost("/api/affiliates/{affiliateId:guid}/proposals/{id:guid}/send", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await proposalService.SendProposalAsync(affiliateId, id);
        return result == null ? Results.NotFound() : Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NOT_SENDABLE", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/proposals/{id:guid}", async (HttpContext ctx, IProposalService proposalService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await proposalService.DeleteProposalAsync(affiliateId, id);
    if (!result) return Results.NotFound();
    return Results.NoContent();
});

// Documento comercial: vigencia y condiciones por defecto (Propuestas > Ajustes) e impuesto que usan las cotizaciones.
app.MapGet("/api/affiliates/{id:guid}/proposal-settings", async (HttpContext ctx, IProposalDocumentService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var dto = await svc.GetSettingsAsync(id);
    return dto is null ? Results.NotFound() : Results.Ok(dto);
}).RequireAuthorization();

app.MapPut("/api/affiliates/{id:guid}/proposal-settings", async (HttpContext ctx, IProposalDocumentService svc, Guid id, UpdateProposalSettingsDto request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var dto = await svc.UpdateSettingsAsync(id, request);
        return dto is null ? Results.NotFound() : Results.Ok(dto);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).RequireAuthorization();

// Bandeja de solicitudes: contadores del menú (cotizaciones de la tienda sin responder, miembros por aprobar,
// propuestas enviadas que esperan al cliente).
app.MapGet("/api/affiliates/{id:guid}/inbox/counts", async (HttpContext ctx, IProposalDocumentService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    return Results.Ok(await svc.GetInboxCountsAsync(id));
}).RequireAuthorization();

app.MapGet("/api/public/proposals/{token:guid}", async (IProposalService proposalService, AppDbContext db, Guid token) =>
{
    var result = await proposalService.GetPublicProposalAsync(token);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Propuesta no encontrada." } });
    // Partes del documento B2B: razón social y RNC del vendedor (su perfil fiscal) y del comprador (su ficha del CRM,
    // por la llave Proposal.CustomerId). Solo sale en la propuesta de ese cliente, que ya está detrás de su token.
    var fiscal = await db.FiscalProfiles.AsNoTracking()
        .Where(f => f.AffiliateId == result.AffiliateId)
        .Select(f => new { f.LegalName, f.Rnc, f.Address })
        .FirstOrDefaultAsync();
    return Results.Ok(new
    {
        businessName = result.Affiliate?.Name ?? "",
        businessCountry = result.Affiliate?.Country,
        businessLanguage = result.Affiliate?.Language,
        // La página de la propuesta sigue la misma política de idioma que la tienda, y comparte la elección del visitante.
        businessLanguagePolicy = result.Affiliate?.LanguagePolicy == "business" ? "business" : "visitor",
        businessSlug = result.Affiliate?.Slug,
        seller = new
        {
            name = result.Affiliate?.Name ?? "",
            legalName = string.IsNullOrWhiteSpace(fiscal?.LegalName) ? null : fiscal!.LegalName,
            taxId = string.IsNullOrWhiteSpace(fiscal?.Rnc) ? null : fiscal!.Rnc,
            address = string.IsNullOrWhiteSpace(fiscal?.Address) ? null : fiscal!.Address,
        },
        buyer = new
        {
            name = result.CustomerName,
            contactName = result.ContactName,
            taxId = string.IsNullOrWhiteSpace(result.Customer?.Rnc) ? null : result.Customer!.Rnc,
        },
        contactName = result.ContactName,
        taxLabel = result.TaxLabel,
        terms = result.Terms,
        businessLogoUrl = result.Affiliate?.LogoUrl,
        businessPrimaryColor = result.Affiliate?.PrimaryColor,
        title = result.Title,
        description = result.Description,
        amount = result.Amount,
        currency = result.Currency,
        status = result.Status,
        expiresAt = result.ExpiresAt,
        acceptedAt = result.AcceptedAt,
        acceptedByName = result.AcceptedByName,
        createdAt = result.CreatedAt,
        attachmentUrl = result.AttachmentUrl,
        attachmentName = result.AttachmentName,
        // Cotización con líneas (vacío = propuesta de monto plano de siempre).
        subtotal = result.Subtotal,
        tax = result.Tax,
        source = result.Source,
        items = result.Items.OrderBy(i => i.SortOrder).Select(i => new
        {
            description = i.Description,
            quantity = i.Quantity,
            unitPrice = i.UnitPrice,
            discountPercent = i.DiscountPercent,
            taxRate = i.TaxRate,
            lineTotal = i.LineTotal,
        }),
    });
})
.AllowAnonymous();

app.MapPost("/api/public/proposals/{token:guid}/accept", async (HttpContext ctx, IProposalService proposalService, Guid token, AcceptProposalRequest request) =>
{
    try
    {
        // IP/user-agent capturados del propio HttpContext (tarea #335) — nunca del body, que el
        // cliente podría falsificar. X-Forwarded-For primero porque en Railway/detrás de proxy
        // RemoteIpAddress es la IP interna del balanceador, no la del visitante real.
        var ip = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                 ?? ctx.Connection.RemoteIpAddress?.ToString();
        var userAgent = ctx.Request.Headers.UserAgent.ToString();
        var result = await proposalService.AcceptPublicProposalAsync(token, request.SignedByName, ip, string.IsNullOrWhiteSpace(userAgent) ? null : userAgent);
        return Results.Ok(new { status = result.Status, acceptedAt = result.AcceptedAt, acceptedByName = result.AcceptedByName });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Propuesta no encontrada." } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NOT_AVAILABLE", message = ex.Message } });
    }
})
.AllowAnonymous();

// ============ TABLE RESERVATION ENDPOINTS (Restaurante) ============
// Separado a propósito de /appointments — ver TableReservation.cs.
app.MapGet("/api/affiliates/{affiliateId:guid}/reservations", async (HttpContext ctx, ITableReservationService reservationService, Guid affiliateId, DateTime? date = null, string? status = null, int page = 1) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await reservationService.GetReservationsAsync(affiliateId, date, status, page);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/reservations/{id:guid}", async (HttpContext ctx, ITableReservationService reservationService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await reservationService.GetReservationAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/reservations", async (HttpContext ctx, ITableReservationService reservationService, Guid affiliateId, TableReservation reservation) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await reservationService.CreateReservationAsync(affiliateId, reservation);
    return Results.Created($"/api/affiliates/{affiliateId}/reservations/{result.Id}", result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/reservations/{id:guid}", async (HttpContext ctx, ITableReservationService reservationService, Guid affiliateId, Guid id, TableReservation reservation) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await reservationService.UpdateReservationAsync(affiliateId, id, reservation);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPatch("/api/affiliates/{affiliateId:guid}/reservations/{id:guid}", async (HttpContext ctx, ITableReservationService reservationService, Guid affiliateId, Guid id, string status) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    // Staff sí puede mover el estado (Confirmar/Sentar/Completar/No-show) — mismo criterio que
    // Appointment: es trabajo del día a día, no crear/editar/borrar reservas completas.
    var result = await reservationService.UpdateReservationStatusAsync(affiliateId, id, status);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/reservations/{id:guid}", async (HttpContext ctx, ITableReservationService reservationService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await reservationService.DeleteReservationAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// ============ SERVICE ENDPOINTS ============
// Mismo hueco que team/customers/appointments tenían: cualquier usuario autenticado podía
// leer/editar el catálogo de servicios de OTRO afiliado con solo cambiar el guid en la URL.
// Confirmado que ningún caller público (plantillas sin login) pega directo a estos endpoints —
// solo el dashboard (space/[slug]/agenda, /api/space/[slug]/services) que ya manda el token.
app.MapGet("/api/affiliates/{affiliateId:guid}/services", async (IServiceService serviceService, Guid affiliateId, HttpContext ctx, string? category = null, string? status = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await serviceService.GetServicesAsync(affiliateId, category, status);
    return Results.Ok(result);
}).RequireAuthorization();

app.MapGet("/api/affiliates/{affiliateId:guid}/services/{id:guid}", async (IServiceService serviceService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await serviceService.GetServiceAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/services", async (IServiceService serviceService, Guid affiliateId, Maalca.Domain.Entities.Service service, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await serviceService.CreateServiceAsync(affiliateId, service);
    return Results.Created($"/api/affiliates/{affiliateId}/services/{result.Id}", result);
}).RequireAuthorization();

app.MapPut("/api/affiliates/{affiliateId:guid}/services/{id:guid}", async (IServiceService serviceService, Guid affiliateId, Guid id, Maalca.Domain.Entities.Service service, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await serviceService.UpdateServiceAsync(affiliateId, id, service);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{affiliateId:guid}/services/{id:guid}", async (IServiceService serviceService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await serviceService.DeleteServiceAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
}).RequireAuthorization();

// ============ ACTIVITIES (Eventos/Actividades -- backlog 2026-09-25) ============
// Mismo gating que /services: lectura exige ser el afiliado activo, escritura ademas exige no
// ser rol Staff. Lanzamiento inicial solo Community (gateado en el frontend, ver SpaceSidebar).
app.MapGet("/api/affiliates/{affiliateId:guid}/activities", async (IActivityService activityService, Guid affiliateId, HttpContext ctx, bool upcomingOnly = false) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await activityService.GetActivitiesAsync(affiliateId, upcomingOnly);
    return Results.Ok(result);
}).RequireAuthorization();

app.MapGet("/api/affiliates/{affiliateId:guid}/activities/{id:guid}", async (IActivityService activityService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await activityService.GetActivityAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/activities", async (IActivityService activityService, Guid affiliateId, Maalca.Domain.Entities.Activity activity, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await activityService.CreateActivityAsync(affiliateId, activity);
    return Results.Created($"/api/affiliates/{affiliateId}/activities/{result.Id}", result);
}).RequireAuthorization();

app.MapPut("/api/affiliates/{affiliateId:guid}/activities/{id:guid}", async (IActivityService activityService, Guid affiliateId, Guid id, Maalca.Domain.Entities.Activity activity, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await activityService.UpdateActivityAsync(affiliateId, id, activity);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{affiliateId:guid}/activities/{id:guid}", async (IActivityService activityService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await activityService.DeleteActivityAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
}).RequireAuthorization();

// ============ COMMUNITY SIGNUPS (inscripciones de voluntarios y eventos -- ver CommunitySignup.cs) ============
// Lectura y cambio de estado: cualquier miembro del negocio (incluido Staff, es trabajo del dia a
// dia, igual que las reservas). Borrar: solo no-Staff.
app.MapGet("/api/affiliates/{affiliateId:guid}/signups", async (ICommunitySignupService signupService, Guid affiliateId, HttpContext ctx, string? kind = null, string? status = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await signupService.ListAsync(affiliateId, kind, status);
    return Results.Ok(result);
}).RequireAuthorization();

app.MapPatch("/api/affiliates/{affiliateId:guid}/signups/{id:guid}", async (ICommunitySignupService signupService, Guid affiliateId, Guid id, string status, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    try
    {
        var result = await signupService.UpdateStatusAsync(affiliateId, id, status);
        if (result == null)
            return Results.NotFound();
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NO_CAPACITY", message = ex.Message } });
    }
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{affiliateId:guid}/signups/{id:guid}", async (ICommunitySignupService signupService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await signupService.DeleteAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
}).RequireAuthorization();

// ============ COMMUNITY PROGRAMS ("Programas" -- rediseno backlog 2026-09-26, reemplaza la
// tabla Service reutilizada. Mismo gating que /activities y /causas. ============
app.MapGet("/api/affiliates/{affiliateId:guid}/programs", async (ICommunityProgramService programService, Guid affiliateId, HttpContext ctx, bool activeOnly = false) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await programService.GetProgramsAsync(affiliateId, activeOnly);
    return Results.Ok(result);
}).RequireAuthorization();

app.MapGet("/api/affiliates/{affiliateId:guid}/programs/{id:guid}", async (ICommunityProgramService programService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await programService.GetProgramAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/programs", async (ICommunityProgramService programService, Guid affiliateId, Maalca.Domain.Entities.CommunityProgram program, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await programService.CreateProgramAsync(affiliateId, program);
    return Results.Created($"/api/affiliates/{affiliateId}/programs/{result.Id}", result);
}).RequireAuthorization();

app.MapPut("/api/affiliates/{affiliateId:guid}/programs/{id:guid}", async (ICommunityProgramService programService, Guid affiliateId, Guid id, Maalca.Domain.Entities.CommunityProgram program, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await programService.UpdateProgramAsync(affiliateId, id, program);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{affiliateId:guid}/programs/{id:guid}", async (ICommunityProgramService programService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await programService.DeleteProgramAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
}).RequireAuthorization();

// ============ DEALER -- inventario de vehiculos (BusinessType.Dealer) ============
// Config del dealer (moneda USD/DOP/ambas, unidad de millaje, mostrar reservados) vive en
// Affiliate.Settings -> "dealer". Ver plans/spec-espacio-dealer.md.
app.MapGet("/api/affiliates/{id:guid}/dealer-vehicles", async (HttpContext ctx, IVehicleListingService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    return Results.Ok(await svc.GetAsync(id));
}).RequireAuthorization();

app.MapPost("/api/affiliates/{id:guid}/dealer-vehicles", async (HttpContext ctx, IVehicleListingService svc, Guid id, UpsertVehicleListingRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateAsync(id, request);
        return Results.Created($"/api/affiliates/{id}/dealer-vehicles/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).RequireAuthorization();

app.MapPut("/api/affiliates/{id:guid}/dealer-vehicles/{vehicleId:guid}", async (HttpContext ctx, IVehicleListingService svc, Guid id, Guid vehicleId, UpsertVehicleListingRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, vehicleId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{id:guid}/dealer-vehicles/{vehicleId:guid}", async (HttpContext ctx, IVehicleListingService svc, Guid id, Guid vehicleId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteAsync(id, vehicleId) ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization();

app.MapGet("/api/affiliates/{id:guid}/dealer-settings", async (HttpContext ctx, IVehicleListingService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetSettingsAsync(id);
    return result is null ? Results.NotFound() : Results.Ok(result);
}).RequireAuthorization();

app.MapPut("/api/affiliates/{id:guid}/dealer-settings", async (HttpContext ctx, IVehicleListingService svc, Guid id, DealerSettingsDto request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateSettingsAsync(id, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).RequireAuthorization();

// Dealer -- interesados (financiamiento, vendo mi carro, prueba de manejo, consultas). Los crea la vitrina
// publica (POST /api/public/affiliates/{slug}/dealer-leads); aqui el dueno los gestiona.
app.MapGet("/api/affiliates/{id:guid}/dealer-leads", async (HttpContext ctx, IVehicleLeadService svc, Guid id, string? status = null) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    return Results.Ok(await svc.GetAsync(id, status));
}).RequireAuthorization();

app.MapGet("/api/affiliates/{id:guid}/dealer-leads/count-new", async (HttpContext ctx, IVehicleLeadService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    return Results.Ok(new { count = await svc.CountNewAsync(id) });
}).RequireAuthorization();

app.MapPut("/api/affiliates/{id:guid}/dealer-leads/{leadId:guid}", async (HttpContext ctx, IVehicleLeadService svc, Guid id, Guid leadId, UpdateVehicleLeadRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, leadId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{id:guid}/dealer-leads/{leadId:guid}", async (HttpContext ctx, IVehicleLeadService svc, Guid id, Guid leadId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteAsync(id, leadId) ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization();

// ============ CAUSAS (Community -- movido de columna JSON a tabla propia, backlog 2026-09-25) ============
// Mismo gating que /services y /activities. Los errores de validacion (ArgumentException, ver
// CausaService) se traducen a 400 igual que antes lo hacia AffiliateService.UpdateContentAsync.
// ============ Avisos para el dueño (badges / campana / Web Push) ============
// Del negocio, no del usuario: leído por uno = leído para todo el equipo. Cualquier rol del negocio los ve.
app.MapGet("/api/affiliates/{affiliateId:guid}/notifications", async (IOwnerNotificationService svc, Guid affiliateId, int? take, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var items = await svc.ListAsync(affiliateId, take ?? 30);
    var summary = await svc.SummaryAsync(affiliateId);
    return Results.Ok(new { items, unread = summary.Unread, unreadByType = summary.UnreadByType });
}).RequireAuthorization();

app.MapGet("/api/affiliates/{affiliateId:guid}/notifications/summary", async (IOwnerNotificationService svc, Guid affiliateId, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    return Results.Ok(await svc.SummaryAsync(affiliateId));
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/notifications/read", async (IOwnerNotificationService svc, Guid affiliateId, MarkNotificationsReadRequest? request, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    await svc.MarkReadAsync(affiliateId, request ?? new MarkNotificationsReadRequest(null, null));
    return Results.Ok(await svc.SummaryAsync(affiliateId));
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/push-subscriptions", async (IOwnerNotificationService svc, Guid affiliateId, PushSubscribeRequest request, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    try
    {
        await svc.SubscribeAsync(affiliateId, request);
        return Results.NoContent();
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/push-subscriptions/remove", async (IOwnerNotificationService svc, Guid affiliateId, PushUnsubscribeRequest request, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    await svc.UnsubscribeAsync(affiliateId, request.Endpoint ?? "");
    return Results.NoContent();
}).RequireAuthorization();

app.MapGet("/api/affiliates/{affiliateId:guid}/causas", async (ICausaService causaService, Guid affiliateId, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await causaService.GetCausasAsync(affiliateId);
    return Results.Ok(result);
}).RequireAuthorization();

app.MapPost("/api/affiliates/{affiliateId:guid}/causas", async (ICausaService causaService, Guid affiliateId, Maalca.Domain.Entities.Causa causa, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await causaService.CreateCausaAsync(affiliateId, causa);
        return Results.Created($"/api/affiliates/{affiliateId}/causas/{result.Id}", result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
}).RequireAuthorization();

app.MapPut("/api/affiliates/{affiliateId:guid}/causas/{id:guid}", async (ICausaService causaService, Guid affiliateId, Guid id, Maalca.Domain.Entities.Causa causa, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await causaService.UpdateCausaAsync(affiliateId, id, causa);
        if (result == null)
            return Results.NotFound();
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
}).RequireAuthorization();

app.MapDelete("/api/affiliates/{affiliateId:guid}/causas/{id:guid}", async (ICausaService causaService, Guid affiliateId, Guid id, HttpContext ctx) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await causaService.DeleteCausaAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
}).RequireAuthorization();

// ============ INVENTORY ENDPOINTS ============
// Antes sin ningún chequeo de pertenencia (igual que /team antes del fix) — mismo gating que el
// resto de /api/affiliates/{id}/...: lectura exige ser el afiliado activo del usuario; escritura
// además exige no ser rol Staff.
app.MapGet("/api/affiliates/{affiliateId:guid}/inventory", async (
    HttpContext ctx, IInventoryService inventoryService, Guid affiliateId,
    string? category = null, string? status = null, int page = 1, string? search = null, bool? lowStock = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await inventoryService.GetInventoryAsync(affiliateId, category, status, page, search, lowStock);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/inventory/{id:guid}", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await inventoryService.GetInventoryItemAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/inventory", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, InventoryItem item) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await inventoryService.CreateInventoryItemAsync(affiliateId, item);
    return Results.Created($"/api/affiliates/{affiliateId}/inventory/{result.Id}", result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/inventory/{id:guid}", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, Guid id, InventoryItem item) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await inventoryService.UpdateInventoryItemAsync(affiliateId, id, item);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/inventory/{id:guid}", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await inventoryService.DeleteInventoryItemAsync(affiliateId, id);
        if (!result)
            return Results.NotFound();
        return Results.NoContent();
    }
    catch (InvalidOperationException ex)
    {
        // En uso en una receta — 409 Conflict, no 400 (no es un dato inválido, es un conflicto de estado).
        return Results.Conflict(new { error = new { code = "IN_USE", message = ex.Message } });
    }
});

app.MapGet("/api/affiliates/{affiliateId:guid}/inventory/summary", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await inventoryService.GetSummaryAsync(affiliateId);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/inventory/photo-index", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    return Results.Ok(await inventoryService.GetPhotoIndexAsync(affiliateId));
});

app.MapGet("/api/affiliates/{affiliateId:guid}/inventory/{itemId:guid}/movements", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, Guid itemId, int page = 1) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await inventoryService.GetMovementsAsync(affiliateId, itemId, page);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/inventory/export", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var csv = await inventoryService.ExportCsvAsync(affiliateId);
    var bytes = System.Text.Encoding.UTF8.GetBytes(csv);
    return Results.File(bytes, "text/csv", "inventario.csv");
});

app.MapPost("/api/affiliates/{affiliateId:guid}/inventory/import", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, ImportInventoryCsvRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.CsvContent))
        return Results.BadRequest(new { error = new { code = "EMPTY_CSV", message = "El archivo CSV está vacío." } });
    var mode = request.Mode?.Trim().ToLowerInvariant();
    if (mode is not (null or "" or "preview" or "skip" or "update"))
        return Results.BadRequest(new { error = new { code = "INVALID_MODE", message = "Modo de importación inválido." } });
    var result = await inventoryService.ImportCsvAsync(affiliateId, request.CsvContent, string.IsNullOrEmpty(mode) ? "skip" : mode);
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/inventory/movements", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, InventoryMovement movement) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await inventoryService.CreateMovementAsync(affiliateId, movement);
        return Results.Created($"/api/affiliates/{affiliateId}/inventory/{movement.InventoryItemId}", result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

// ============ RECETA (ProductIngredient) — Restaurante: Dish -> [InventoryItem, cantidad] ============
// Mismo gating que /inventory: lectura exige ser el afiliado activo, escritura además exige no
// ser Staff. Reemplazo total por PUT — el editor de plato siempre manda la receta completa.
app.MapGet("/api/affiliates/{affiliateId:guid}/products/{productId:guid}/ingredients", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, Guid productId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await inventoryService.GetRecipeAsync(affiliateId, productId);
    return Results.Ok(result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/products/{productId:guid}/ingredients", async (HttpContext ctx, IInventoryService inventoryService, Guid affiliateId, Guid productId, SetRecipeRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await inventoryService.SetRecipeAsync(affiliateId, productId, request.Items.ToList());
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

// ============ MAALCA COMUNIDAD (Fase 1) — inventario, recetas, combos, /serve, métricas ============
// Ownership check a nivel de grupo (endpoint filter): TODO endpoint de Comunidad bajo
// /api/affiliates/{affiliateId}/ exige que {affiliateId} sea el active_affiliate_id del usuario —
// no depende de que cada handler se acuerde de chequearlo. Escritura además exige no ser Staff
// (mismo gating que /inventory); /serve sí se permite a Staff porque servir platos es operación
// diaria, no administración.
var community = app.MapGroup("/api/affiliates/{affiliateId:guid}")
    .RequireAuthorization()
    .AddEndpointFilter(async (efc, next) =>
    {
        var ctx = efc.HttpContext;
        if (ctx.User.FindFirst("active_affiliate_id")?.Value != ctx.Request.RouteValues["affiliateId"]?.ToString())
            return Results.Forbid();
        return await next(efc);
    });

static bool IsStaff(HttpContext ctx) => ctx.User.FindFirst("role")?.Value == "Staff";
static IResult CommunityBadRequest(InvalidOperationException ex)
    => Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
static IResult CommunityInUse(InvalidOperationException ex)
    => Results.Conflict(new { error = new { code = "IN_USE", message = ex.Message } });

// --- Inventory items (vista Comunidad de la tabla InventoryItems existente) ---
community.MapGet("/inventory-items", async (ICommunityService svc, Guid affiliateId, DateOnly? expiringBefore) =>
    Results.Ok(await svc.GetInventoryItemsAsync(affiliateId, expiringBefore)));

community.MapGet("/inventory-items/{id:guid}", async (ICommunityService svc, Guid affiliateId, Guid id) =>
    await svc.GetInventoryItemAsync(affiliateId, id) is { } item ? Results.Ok(item) : Results.NotFound());

community.MapPost("/inventory-items", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, UpsertCommunityInventoryItemRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        var item = await svc.CreateInventoryItemAsync(affiliateId, request);
        return Results.Created($"/api/affiliates/{affiliateId}/inventory-items/{item.Id}", item);
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapPut("/inventory-items/{id:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id, UpsertCommunityInventoryItemRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.UpdateInventoryItemAsync(affiliateId, id, request) is { } item ? Results.Ok(item) : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapDelete("/inventory-items/{id:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.DeleteInventoryItemAsync(affiliateId, id) ? Results.NoContent() : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityInUse(ex); }
});

// --- Recipes ---
community.MapGet("/recipes", async (ICommunityService svc, Guid affiliateId) =>
    Results.Ok(await svc.GetRecipesAsync(affiliateId)));

community.MapGet("/recipes/{id:guid}", async (ICommunityService svc, Guid affiliateId, Guid id) =>
    await svc.GetRecipeAsync(affiliateId, id) is { } recipe ? Results.Ok(recipe) : Results.NotFound());

community.MapPost("/recipes", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, UpsertRecipeRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        var recipe = await svc.CreateRecipeAsync(affiliateId, request);
        return Results.Created($"/api/affiliates/{affiliateId}/recipes/{recipe.Id}", recipe);
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapPut("/recipes/{id:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id, UpsertRecipeRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.UpdateRecipeAsync(affiliateId, id, request) is { } recipe ? Results.Ok(recipe) : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapDelete("/recipes/{id:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.DeleteRecipeAsync(affiliateId, id) ? Results.NoContent() : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityInUse(ex); }
});

// --- Recipe ingredients (cada cambio recalcula CostPerServing y el CostPerPlate de sus combos) ---
community.MapGet("/recipes/{id:guid}/ingredients", async (ICommunityService svc, Guid affiliateId, Guid id) =>
    await svc.GetRecipeIngredientsAsync(affiliateId, id) is { } lines ? Results.Ok(lines) : Results.NotFound());

community.MapPost("/recipes/{id:guid}/ingredients", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id, UpsertRecipeIngredientRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.AddRecipeIngredientAsync(affiliateId, id, request) is { } recipe
            ? Results.Created($"/api/affiliates/{affiliateId}/recipes/{id}/ingredients", recipe)
            : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapPut("/recipes/{id:guid}/ingredients/{ingredientId:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id, Guid ingredientId, UpsertRecipeIngredientRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.UpdateRecipeIngredientAsync(affiliateId, id, ingredientId, request) is { } recipe ? Results.Ok(recipe) : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapDelete("/recipes/{id:guid}/ingredients/{ingredientId:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id, Guid ingredientId) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteRecipeIngredientAsync(affiliateId, id, ingredientId) is { } recipe ? Results.Ok(recipe) : Results.NotFound();
});

// --- Combos ---
community.MapGet("/combos", async (ICommunityService svc, Guid affiliateId) =>
    Results.Ok(await svc.GetCombosAsync(affiliateId)));

community.MapGet("/combos/{id:guid}", async (ICommunityService svc, Guid affiliateId, Guid id) =>
    await svc.GetComboAsync(affiliateId, id) is { } combo ? Results.Ok(combo) : Results.NotFound());

community.MapPost("/combos", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, UpsertComboRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        var combo = await svc.CreateComboAsync(affiliateId, request);
        return Results.Created($"/api/affiliates/{affiliateId}/combos/{combo.Id}", combo);
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapPut("/combos/{id:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id, UpsertComboRequest request) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    try
    {
        return await svc.UpdateComboAsync(affiliateId, id, request) is { } combo ? Results.Ok(combo) : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapDelete("/combos/{id:guid}", async (HttpContext ctx, ICommunityService svc, Guid affiliateId, Guid id) =>
{
    if (IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteComboAsync(affiliateId, id) ? Results.NoContent() : Results.NotFound();
});

// Fuente ÚNICA de "comidas servidas": cada llamada queda como un ComboServing.
community.MapPost("/combos/{id:guid}/serve", async (ICommunityService svc, Guid affiliateId, Guid id, ServeComboRequest request) =>
{
    try
    {
        return await svc.ServeComboAsync(affiliateId, id, request.Quantity) is { } result ? Results.Ok(result) : Results.NotFound();
    }
    catch (InvalidOperationException ex) { return CommunityBadRequest(ex); }
});

community.MapGet("/community-metrics", async (ICommunityService svc, Guid affiliateId) =>
    Results.Ok(await svc.GetMetricsAsync(affiliateId)));

// ============ MODIFIER GROUPS (grupos de modificadores reutilizables — Restaurante) ============
// Mismo gating que Receta/Inventario: lectura exige ser el afiliado activo, escritura además
// exige no ser Staff. Un ModifierGroup ("Guarnición") es reutilizable — se enlaza a muchos
// Product a la vez vía /products/{productId}/modifier-groups (reemplazo total por PUT).
app.MapGet("/api/affiliates/{affiliateId:guid}/modifier-groups", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await modifierService.GetGroupsAsync(affiliateId);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/modifier-groups/{id:guid}", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await modifierService.GetGroupAsync(affiliateId, id);
    return result == null ? Results.NotFound() : Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/modifier-groups", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId, CreateModifierGroupRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await modifierService.CreateGroupAsync(affiliateId, request);
    return Results.Created($"/api/affiliates/{affiliateId}/modifier-groups/{result.Id}", result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/modifier-groups/{id:guid}", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId, Guid id, UpdateModifierGroupRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await modifierService.UpdateGroupAsync(affiliateId, id, request);
    return result == null ? Results.NotFound() : Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/modifier-groups/{id:guid}", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var deleted = await modifierService.DeleteGroupAsync(affiliateId, id);
        return deleted ? Results.NoContent() : Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

app.MapGet("/api/affiliates/{affiliateId:guid}/products/{productId:guid}/modifier-groups", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId, Guid productId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await modifierService.GetProductModifierGroupsAsync(affiliateId, productId);
    return Results.Ok(result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/products/{productId:guid}/modifier-groups", async (HttpContext ctx, IModifierService modifierService, Guid affiliateId, Guid productId, SetProductModifierGroupsRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await modifierService.SetProductModifierGroupsAsync(affiliateId, productId, request.ModifierGroupIds.ToList());
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_OPERATION", message = ex.Message } });
    }
});

// ============ QUEUE ENDPOINTS (fila de espera — walk-ins de Barbería) ============
app.MapGet("/api/affiliates/{affiliateId:guid}/queue", async (HttpContext ctx, IQueueService queueService, Guid affiliateId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await queueService.GetQueueAsync(affiliateId);
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/queue", async (HttpContext ctx, IQueueService queueService, Guid affiliateId, QueueEntry entry) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await queueService.AddToQueueAsync(affiliateId, entry);
    return Results.Created($"/api/affiliates/{affiliateId}/queue/{result.Id}", result);
});

app.MapPatch("/api/affiliates/{affiliateId:guid}/queue/{id:guid}", async (HttpContext ctx, IQueueService queueService, Guid affiliateId, Guid id, string status, Guid? barberId = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await queueService.UpdateQueueEntryAsync(affiliateId, id, status, barberId);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

// ============ TEAM ENDPOINTS (personal operativo del negocio — meseros, barberos, etc.;
// distinto de /api/affiliates/{id}/collaborators, que es quién puede iniciar sesión en el
// dashboard) ============
// Estos endpoints venían del dashboard legacy sin ningún chequeo de pertenencia — cualquier
// usuario autenticado podía leer/editar el staff de OTRO afiliado con solo cambiar el guid en
// la URL. Se agrega el mismo gating que el resto de /api/affiliates/{id}/... : lectura requiere
// que sea el afiliado activo del usuario; escritura además exige que no sea rol Staff.
app.MapGet("/api/affiliates/{affiliateId:guid}/team", async (HttpContext ctx, ITeamService teamService, Guid affiliateId, string? department = null, string? status = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await teamService.GetTeamAsync(affiliateId, department, status);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/team/{id:guid}", async (HttpContext ctx, ITeamService teamService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await teamService.GetTeamMemberAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/team", async (HttpContext ctx, ITeamService teamService, Guid affiliateId, TeamMember member) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await teamService.CreateTeamMemberAsync(affiliateId, member);
    return Results.Created($"/api/affiliates/{affiliateId}/team/{result.Id}", result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/team/{id:guid}", async (HttpContext ctx, ITeamService teamService, Guid affiliateId, Guid id, TeamMember member) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await teamService.UpdateTeamMemberAsync(affiliateId, id, member);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/team/{id:guid}", async (HttpContext ctx, ITeamService teamService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await teamService.DeleteTeamMemberAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// ============ GESTIÓN DE EQUIPO: PONCHE + NÓMINA + TAREAS ============
// Módulo "workforce" — ponche de entrada/salida por PIN (kiosko público, sin login de
// empleado), corrección manual, reporte de nómina (horas × tarifa) y tareas asignadas.

app.MapPost("/api/affiliates/{affiliateId:guid}/team/{teamMemberId:guid}/pin", async (
    HttpContext ctx, ITimeClockService timeClockService, Guid affiliateId, Guid teamMemberId) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var pin = await timeClockService.RegeneratePinAsync(affiliateId, teamMemberId);
        return Results.Ok(new { pin });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
});

app.MapGet("/api/affiliates/{affiliateId:guid}/time-entries", async (
    HttpContext ctx, ITimeClockService timeClockService, Guid affiliateId, Guid? teamMemberId, DateTime? from, DateTime? to) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    // Horas/nómina son datos sensibles del equipo — a diferencia de /team (que Staff sí puede
    // leer), esto queda reservado a Owner/Manager.
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await timeClockService.GetTimeEntriesAsync(affiliateId, teamMemberId, from, to);
    return Results.Ok(result);
});

app.MapPatch("/api/affiliates/{affiliateId:guid}/time-entries/{id:guid}", async (
    HttpContext ctx, ITimeClockService timeClockService, Guid affiliateId, Guid id, UpdateTimeEntryRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await timeClockService.UpdateTimeEntryAsync(affiliateId, id, request);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/time-entries/{id:guid}", async (
    HttpContext ctx, ITimeClockService timeClockService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await timeClockService.DeleteTimeEntryAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

app.MapGet("/api/affiliates/{affiliateId:guid}/payroll", async (
    HttpContext ctx, ITimeClockService timeClockService, Guid affiliateId, DateTime from, DateTime to) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await timeClockService.GetPayrollAsync(affiliateId, from, to);
    return Results.Ok(result);
});

// Ponche público (sin login) — la posesión del PIN + estar frente al kiosko del negocio es la
// autenticación, mismo criterio que el resto de los flujos públicos del proyecto.
app.MapGet("/api/public/affiliates/{slug}/ponche-team", async (ITimeClockService timeClockService, string slug) =>
{
    var result = await timeClockService.GetPonchePickerAsync(slug);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapPost("/api/public/affiliates/{slug}/ponche/{teamMemberId:guid}/clock", async (
    ITimeClockService timeClockService, string slug, Guid teamMemberId, ClockRequest request) =>
{
    try
    {
        var result = await timeClockService.ClockAsync(slug, teamMemberId, request.Pin);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "No encontrado." } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_PIN", message = ex.Message } });
    }
})
.AllowAnonymous();

// ── Tareas asignadas ──────────────────────────────────────────────
app.MapGet("/api/affiliates/{affiliateId:guid}/tasks", async (
    HttpContext ctx, IStaffTaskService taskService, Guid affiliateId, Guid? teamMemberId, string? status) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await taskService.GetTasksAsync(affiliateId, teamMemberId, status);
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/tasks", async (
    HttpContext ctx, IStaffTaskService taskService, Guid affiliateId, StaffTaskRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Title))
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = "El título es requerido." } });
    var result = await taskService.CreateTaskAsync(affiliateId, request);
    return Results.Created($"/api/affiliates/{affiliateId}/tasks/{result.Id}", result);
});

app.MapPatch("/api/affiliates/{affiliateId:guid}/tasks/{id:guid}", async (
    HttpContext ctx, IStaffTaskService taskService, Guid affiliateId, Guid id, StaffTaskRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await taskService.UpdateTaskAsync(affiliateId, id, request);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

// Cambiar solo el estado sí lo puede hacer Staff — es la acción de "marcar hecha mi tarea",
// distinta de editar/reasignar (reservado a Owner/Manager en el PATCH completo de arriba).
app.MapPatch("/api/affiliates/{affiliateId:guid}/tasks/{id:guid}/status", async (
    HttpContext ctx, IStaffTaskService taskService, Guid affiliateId, Guid id, StaffTaskStatusRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    try
    {
        var result = await taskService.UpdateTaskStatusAsync(affiliateId, id, request.Status);
        if (result == null)
            return Results.NotFound();
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/tasks/{id:guid}", async (
    HttpContext ctx, IStaffTaskService taskService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await taskService.DeleteTaskAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// ============ PRODUCT ENDPOINTS ============
app.MapGet("/api/affiliates/{affiliateId:guid}/products", async (IProductService productService, Guid affiliateId, string? category = null, string? status = null) =>
{
    var result = await productService.GetProductsAsync(affiliateId, category, status);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/products/{id:guid}", async (IProductService productService, Guid affiliateId, Guid id) =>
{
    var result = await productService.GetProductAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapPost("/api/affiliates/{affiliateId:guid}/products", async (IProductService productService, Guid affiliateId, Product product) =>
{
    var result = await productService.CreateProductAsync(affiliateId, product);
    return Results.Created($"/api/affiliates/{affiliateId}/products/{result.Id}", result);
});

app.MapPut("/api/affiliates/{affiliateId:guid}/products/{id:guid}", async (IProductService productService, Guid affiliateId, Guid id, Product product) =>
{
    var result = await productService.UpdateProductAsync(affiliateId, id, product);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/products/{id:guid}", async (IProductService productService, Guid affiliateId, Guid id) =>
{
    var result = await productService.DeleteProductAsync(affiliateId, id);
    if (!result)
        return Results.NotFound();
    return Results.NoContent();
});

// ============ INVOICE ENDPOINTS (Servicios/Profesionales — facturar trabajo realizado) ============
app.MapGet("/api/affiliates/{affiliateId:guid}/invoices", async (HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, string? status = null, DateTime? dateFrom = null, DateTime? dateTo = null) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await invoiceService.GetInvoicesAsync(affiliateId, status, dateFrom, dateTo);
    return Results.Ok(result);
});

app.MapGet("/api/affiliates/{affiliateId:guid}/invoices/{id:guid}", async (HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    var result = await invoiceService.GetInvoiceAsync(affiliateId, id);
    if (result == null)
        return Results.NotFound();
    return Results.Ok(result);
});

// El cliente manda las líneas sueltas (sin InvoiceId, que todavía no existe) — CreateInvoiceRequest
// las separa de la entidad Invoice en sí para que el servicio recalcule Subtotal/Total a partir
// de las líneas reales, en vez de confiar en un total que el cliente podría mandar manipulado.
app.MapPost("/api/affiliates/{affiliateId:guid}/invoices", async (HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, CreateInvoiceRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var invoice = new Invoice
    {
        CustomerId = request.CustomerId,
        Tax = request.Tax,
        DueDate = request.DueDate,
        Notes = request.Notes,
    };
    var items = request.Items
        .Select(i => new InvoiceItem { Description = i.Description, Quantity = i.Quantity, UnitPrice = i.UnitPrice })
        .ToList();
    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    var result = await invoiceService.CreateInvoiceAsync(affiliateId, invoice, items, request.ReplacesInvoiceId, actorId, actorName);
    return Results.Created($"/api/affiliates/{affiliateId}/invoices/{result.Id}", result);
});

// UpdateInvoiceRequest en vez del Invoice crudo — "Marcar pagada" sigue mandando este mismo
// endpoint sin Items (solo status/paidDate), mientras que "Editar" (solo mientras Pending/
// Overdue, ver InvoicesContent) manda Items y dispara la recalculación de líneas/total en
// InvoiceService.UpdateInvoiceAsync, que tira InvalidOperationException si ya no se puede editar.
app.MapPut("/api/affiliates/{affiliateId:guid}/invoices/{id:guid}", async (HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, Guid id, UpdateInvoiceRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var invoice = new Invoice
    {
        CustomerId = request.CustomerId,
        Subtotal = request.Subtotal,
        Tax = request.Tax,
        Total = request.Total,
        Status = request.Status,
        DueDate = request.DueDate,
        PaidDate = request.PaidDate,
        Notes = request.Notes,
    };
    var items = request.Items?.Select(i => new InvoiceItem { Description = i.Description, Quantity = i.Quantity, UnitPrice = i.UnitPrice }).ToList();
    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    try
    {
        var result = await invoiceService.UpdateInvoiceAsync(affiliateId, id, invoice, items, actorId, actorName);
        if (result == null)
            return Results.NotFound();
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVOICE_LOCKED", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{affiliateId:guid}/invoices/{id:guid}", async (HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    try
    {
        var result = await invoiceService.DeleteInvoiceAsync(affiliateId, id);
        if (!result)
            return Results.NotFound();
        return Results.NoContent();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVOICE_LOCKED", message = ex.Message } });
    }
});

// Anular — no se edita ni se borra el original (documento financiero). Para "corregir" algo el
// dueño anula esta y crea una nueva factura con replacesInvoiceId (ver POST /invoices arriba).
app.MapPost("/api/affiliates/{affiliateId:guid}/invoices/{id:guid}/void", async (
    HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, Guid id, VoidInvoiceRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Reason))
        return Results.BadRequest(new { error = new { code = "REASON_REQUIRED", message = "Indica el motivo de la anulación." } });

    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    try
    {
        var result = await invoiceService.VoidInvoiceAsync(affiliateId, id, request.Reason.Trim(), actorId, actorName);
        if (result is null)
            return Results.NotFound();
        return Results.Ok(result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } });
    }
});

// Pago real por Stripe Connect (direct charge en la cuenta del afiliado) — genera un Checkout
// Session hospedado y devuelve la URL para copiar/mandar por WhatsApp o email (ver
// InvoiceNotificationService). "Marcar pagada" manual sigue existiendo aparte (PUT de arriba),
// para cash/transferencia/Zelle.
app.MapPost("/api/affiliates/{affiliateId:guid}/invoices/{id:guid}/checkout", async (
    HttpContext ctx, IInvoiceService invoiceService, Guid affiliateId, Guid id, CreateInvoiceCheckoutRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();

    var actorId = ctx.User.FindFirst("sub")?.Value;
    var actorName = ctx.User.FindFirst("email")?.Value;
    try
    {
        var checkoutUrl = await invoiceService.CreateInvoiceCheckoutAsync(affiliateId, id, request.SuccessUrl, request.CancelUrl, actorId, actorName);
        if (checkoutUrl is null)
            return Results.NotFound();
        return Results.Ok(new { checkoutUrl });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } });
    }
});

// ============ CONTRATOS Y COBROS (clientes por contrato: crédito, abonos, estado de cuenta, antigüedad) ============
// Lectura: cualquier miembro del negocio activo (igual que /invoices). Escritura: no Staff.
static IResult BillingConflict(InvalidOperationException ex) =>
    Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } });

app.MapGet("/api/affiliates/{id:guid}/contracts", async (HttpContext ctx, IContractService svc, Guid id, Guid? customerId = null, bool? active = null) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetAllAsync(id, customerId, active)));

app.MapGet("/api/affiliates/{id:guid}/contracts/{contractId:guid}", async (HttpContext ctx, IContractService svc, Guid id, Guid contractId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetAsync(id, contractId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPost("/api/affiliates/{id:guid}/contracts", async (HttpContext ctx, IContractService svc, Guid id, UpsertContractRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/contracts/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/contracts/{contractId:guid}", async (HttpContext ctx, IContractService svc, Guid id, Guid contractId, UpsertContractRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, contractId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

// "Borrar" = desactivar (soft-delete): el contrato queda en el historial con su fecha de fin.
app.MapDelete("/api/affiliates/{id:guid}/contracts/{contractId:guid}", async (HttpContext ctx, IContractService svc, Guid id, Guid contractId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    var result = await svc.DeactivateAsync(id, contractId, ctx.User.FindFirst("sub")?.Value);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// Plantilla del documento de contrato (texto con etiquetas {{cliente}}…) y el documento ya llenado para imprimir.
app.MapGet("/api/affiliates/{id:guid}/contract-template", async (HttpContext ctx, IContractService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetTemplateAsync(id)));

app.MapPut("/api/affiliates/{id:guid}/contract-template", async (HttpContext ctx, IContractService svc, Guid id, SaveContractTemplateRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.SaveTemplateAsync(id, request, ctx.User.FindFirst("sub")?.Value)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/contract-template", async (HttpContext ctx, IContractService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) || IsStaff(ctx) ? Results.Forbid() : Results.Ok(await svc.ResetTemplateAsync(id)));

app.MapGet("/api/affiliates/{id:guid}/contracts/{contractId:guid}/document", async (HttpContext ctx, IContractService svc, Guid id, Guid contractId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.RenderDocumentAsync(id, contractId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// Idempotente por idempotencyKey: 201 si crea, 200 si la clave ya existía (reintento con mala señal).
app.MapPost("/api/affiliates/{id:guid}/payments", async (HttpContext ctx, IBillingService svc, Guid id, RegisterPaymentRequest request) =>
{
    // Registrar un abono: dueño, gerente y el cajero (perfil "cashier"); el resto de Empleados no.
    var isCashier = ctx.User.FindFirst("profile")?.Value == AccessProfiles.Cashier;
    if (!IsActiveAffiliate(ctx, id) || (IsStaff(ctx) && !isCashier)) return Results.Forbid();
    try
    {
        var result = await svc.RegisterPaymentAsync(id, request, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value);
        return result.Duplicate
            ? Results.Ok(result)
            : Results.Created($"/api/affiliates/{id}/customers/{request.CustomerId}/payments", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/customers/{customerId:guid}/payments", async (HttpContext ctx, IBillingService svc, Guid id, Guid customerId, int take = 100) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetPaymentsAsync(id, customerId, take)));

app.MapGet("/api/affiliates/{id:guid}/customers/{customerId:guid}/statement", async (HttpContext ctx, IBillingService svc, Guid id, Guid customerId, DateTime? asOf = null) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetStatementAsync(id, customerId, asOf);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapGet("/api/affiliates/{id:guid}/receivables/aging", async (HttpContext ctx, IBillingService svc, Guid id, DateTime? asOf = null) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetAgingAsync(id, asOf)));

// ============ ENVASES RETORNABLES (tipos, anaqueles con QR, movimientos y saldo por cliente) ============
// Lectura: cualquier miembro del negocio activo. Catálogo (tipos/anaqueles): no Staff.
// Movimientos y resolver QR: también Staff, porque es lo que hace el conductor en ruta con la PWA.
app.MapGet("/api/affiliates/{id:guid}/container-types", async (HttpContext ctx, IContainerService svc, Guid id, bool includeInactive = false) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetTypesAsync(id, includeInactive)));

app.MapPost("/api/affiliates/{id:guid}/container-types", async (HttpContext ctx, IContainerService svc, Guid id, UpsertContainerTypeRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateTypeAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/container-types/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/container-types/{typeId:guid}", async (HttpContext ctx, IContainerService svc, Guid id, Guid typeId, UpsertContainerTypeRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateTypeAsync(id, typeId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/anaqueles", async (HttpContext ctx, IContainerService svc, Guid id, Guid? customerId = null, string? status = null) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetAnaquelesAsync(id, customerId, status)));

// El conductor escanea el QR → anaquel + cliente + envases que tiene en su poder.
app.MapGet("/api/affiliates/{id:guid}/anaqueles/by-qr/{code}", async (HttpContext ctx, IContainerService svc, Guid id, string code) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.ResolveQrAsync(id, code);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPost("/api/affiliates/{id:guid}/anaqueles", async (HttpContext ctx, IContainerService svc, Guid id, UpsertAnaquelRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateAnaquelAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/anaqueles/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/anaqueles/{anaquelId:guid}", async (HttpContext ctx, IContainerService svc, Guid id, Guid anaquelId, UpsertAnaquelRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAnaquelAsync(id, anaquelId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Idempotente por idempotencyKey: 201 si crea, 200 si la clave ya existía (reintento con mala señal en ruta).
app.MapPost("/api/affiliates/{id:guid}/container-movements", async (HttpContext ctx, IContainerService svc, Guid id, RegisterContainerMovementRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    try
    {
        var result = await svc.RegisterMovementAsync(id, request, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value);
        return result.Duplicate
            ? Results.Ok(result)
            : Results.Created($"/api/affiliates/{id}/customers/{result.Movement.CustomerId}/container-movements", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/customers/{customerId:guid}/container-balance", async (HttpContext ctx, IContainerService svc, Guid id, Guid customerId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetBalanceAsync(id, customerId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapGet("/api/affiliates/{id:guid}/customers/{customerId:guid}/container-movements", async (HttpContext ctx, IContainerService svc, Guid id, Guid customerId, int take = 100) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetMovementsAsync(id, customerId, take)));

// ============ VEHÍCULOS, RUTAS Y ENTREGAS (reparto con la PWA del conductor) ============
// Lectura: cualquier miembro del negocio activo. Vehículos y planificación (crear/editar/cancelar ruta): no Staff.
// Lo que hace el conductor en ruta — salir, registrar entrega/cobro, saltar parada, cerrar — también lo puede Staff.
app.MapGet("/api/affiliates/{id:guid}/vehicles", async (HttpContext ctx, IRouteService svc, Guid id, bool includeInactive = false) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetVehiclesAsync(id, includeInactive)));

app.MapPost("/api/affiliates/{id:guid}/vehicles", async (HttpContext ctx, IRouteService svc, Guid id, UpsertVehicleRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateVehicleAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/vehicles/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/vehicles/{vehicleId:guid}", async (HttpContext ctx, IRouteService svc, Guid id, Guid vehicleId, UpsertVehicleRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateVehicleAsync(id, vehicleId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// ── Rutas fijas: se crean solas cada día marcado (GetRoutes/GetMyRoutes las generan al listar). Solo administración. ──
app.MapGet("/api/affiliates/{id:guid}/route-templates", async (HttpContext ctx, IRouteService svc, Guid id, bool includeInactive = false) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return Results.Ok(await svc.GetTemplatesAsync(id, includeInactive));
});

app.MapPost("/api/affiliates/{id:guid}/route-templates", async (HttpContext ctx, IRouteService svc, Guid id, UpsertRouteTemplateRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateTemplateAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/route-templates/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/route-templates/{templateId:guid}", async (HttpContext ctx, IRouteService svc, Guid id, Guid templateId, UpsertRouteTemplateRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateTemplateAsync(id, templateId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/routes", async (HttpContext ctx, IRouteService svc, Guid id, DateOnly? from = null, DateOnly? to = null, string? status = null) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    return allowed ? Results.Ok(await svc.GetRoutesAsync(id, from, to, status, driverId)) : Results.Ok(Array.Empty<RouteDto>());
});

// Las rutas de hoy (o de la fecha dada) del conductor que consulta, que aún no cerraron. Para la pantalla inicial de la PWA.
app.MapGet("/api/affiliates/{id:guid}/routes/mine", async (HttpContext ctx, IRouteService svc, Guid id, DateOnly? date = null) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var driverId = await svc.FindDriverIdAsync(id, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value);
    return driverId.HasValue ? Results.Ok(await svc.GetMyRoutesAsync(id, driverId.Value, date)) : Results.Ok(Array.Empty<RouteDto>());
});

app.MapGet("/api/affiliates/{id:guid}/routes/{routeId:guid}", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    var result = await svc.GetRouteAsync(id, routeId, driverId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// Paquete completo de la ruta para trabajarla desde el celular (paradas, saldos, envases, anaqueles, precios).
app.MapGet("/api/affiliates/{id:guid}/routes/{routeId:guid}/driver-sheet", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    var result = await svc.GetDriverSheetAsync(id, routeId, driverId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPost("/api/affiliates/{id:guid}/routes", async (HttpContext ctx, IRouteService svc, Guid id, UpsertRouteRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateRouteAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/routes/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/routes/{routeId:guid}", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, UpsertRouteRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateRouteAsync(id, routeId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/cancel", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CancelRouteAsync(id, routeId, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/start", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, StartRouteRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    try
    {
        var result = await svc.StartRouteAsync(id, routeId, request, ctx.User.FindFirst("sub")?.Value, driverId);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/close", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, CloseRouteRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    try
    {
        var result = await svc.CloseRouteAsync(id, routeId, request, ctx.User.FindFirst("sub")?.Value, driverId);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/routes/{routeId:guid}/reconciliation", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    var result = await svc.GetReconciliationAsync(id, routeId, driverId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// Idempotente por idempotencyKey: 201 si crea, 200 si la clave ya existía (reintento con mala señal en ruta).
app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}/delivery", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, Guid stopId, RegisterDeliveryRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    try
    {
        var result = await svc.RegisterDeliveryAsync(id, routeId, stopId, request, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value, driverId);
        if (result is null) return Results.NotFound();
        return result.Duplicate
            ? Results.Ok(result)
            : Results.Created($"/api/affiliates/{id}/routes/{routeId}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}/skip", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, Guid stopId, SkipStopRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, svc, id);
    if (!allowed) return Results.NotFound();
    try
    {
        var result = await svc.SkipStopAsync(id, routeId, stopId, request, ctx.User.FindFirst("sub")?.Value, driverId);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

// ── Ruta amarrada: paradas con pedido u orden de servicio, y tripulación. Solo administración (el Staff opera su ruta). ──
app.MapGet("/api/affiliates/{id:guid}/routes/unrouted", async (HttpContext ctx, IRouteService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return Results.Ok(await svc.GetUnroutedAsync(id));
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, AddRouteStopRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.AddStopAsync(id, routeId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, Guid stopId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.RemoveStopAsync(id, routeId, stopId, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/routes/{routeId:guid}/crew", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    var result = await svc.GetCrewAsync(id, routeId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPut("/api/affiliates/{id:guid}/routes/{routeId:guid}/crew", async (HttpContext ctx, IRouteService svc, Guid id, Guid routeId, SetRouteCrewRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.SetCrewAsync(id, routeId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

// ── Modo camión: "llegué"/"salí" por parada y ubicación en vivo desde el teléfono del conductor. ──
// El Staff solo opera sus rutas (DriverScopeAsync). La posición viaja a /position cada pocos segundos mientras la ruta está en curso.
app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}/arrive", async (HttpContext ctx, IRouteService routes, IRouteTrackingService svc, Guid id, Guid routeId, Guid stopId, ArriveStopRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, routes, id);
    if (!allowed) return Results.NotFound();
    try
    {
        var result = await svc.ArriveAsync(id, routeId, stopId, request, ctx.User.FindFirst("sub")?.Value, driverId);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/stops/{stopId:guid}/depart", async (HttpContext ctx, IRouteService routes, IRouteTrackingService svc, Guid id, Guid routeId, Guid stopId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, routes, id);
    if (!allowed) return Results.NotFound();
    try
    {
        var result = await svc.DepartAsync(id, routeId, stopId, ctx.User.FindFirst("sub")?.Value, driverId);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/routes/{routeId:guid}/position", async (HttpContext ctx, IRouteService routes, IRouteTrackingService svc, Guid id, Guid routeId, PositionRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var (allowed, driverId) = await DriverScopeAsync(ctx, routes, id);
    if (!allowed) return Results.NotFound();
    try { return await svc.PostPositionAsync(id, routeId, request, driverId) ? Results.NoContent() : Results.NotFound(); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (InvalidOperationException ex) { return BillingConflict(ex); }
});

// Rutas en curso con su última posición. Solo dueño/gerente (no Staff).
app.MapGet("/api/affiliates/{id:guid}/routes/live", async (HttpContext ctx, IRouteTrackingService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) || IsStaff(ctx) ? Results.Forbid() : Results.Ok(await svc.GetLiveAsync(id)));

// Tablero del dueño: cobros y entregas de hoy. Es financiero: solo dueño/gerente, nunca Staff.
app.MapGet("/api/affiliates/{id:guid}/board/today", async (HttpContext ctx, IOwnerBoardService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) || IsStaff(ctx) ? Results.Forbid() : Results.Ok(await svc.GetTodayAsync(id)));

// Facturación de entregas por ciclo de cobro (clientes a crédito). Solo dueño/gerente (no Staff).
// GET: qué hay por facturar. POST: dryRun=true (por defecto) simula; dryRun=false crea una factura por cliente.
app.MapGet("/api/affiliates/{id:guid}/billing/unbilled-deliveries", async (HttpContext ctx, IDeliveryBillingService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) || IsStaff(ctx) ? Results.Forbid() : Results.Ok(await svc.GetUnbilledAsync(id)));

app.MapPost("/api/affiliates/{id:guid}/billing/bill-deliveries", async (HttpContext ctx, IDeliveryBillingService svc, Guid id, BillDeliveriesRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        return Results.Ok(await svc.BillAsync(id, request, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value));
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Importación masiva de clientes: la web manda las filas ya mapeadas. dryRun=true (por defecto) solo valida.
app.MapPost("/api/affiliates/{id:guid}/customers/import", async (HttpContext ctx, ICustomerImportService svc, Guid id, ImportCustomersRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        return Results.Ok(await svc.ImportAsync(id, request, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value));
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// ============ AUDIT LOG ENDPOINTS ============
// Arranca instrumentado en Facturación (crear/cobrar/anular una factura); cualquier otro
// servicio puede sumarse llamando IAuditLogService.LogAsync sin tocar este endpoint — la lista
// ya es transversal a toda la actividad del afiliado (entityType es opcional).
app.MapGet("/api/affiliates/{affiliateId:guid}/audit-logs", async (
    HttpContext ctx, IAuditLogService auditLogService, Guid affiliateId, string? entityType = null, Guid? entityId = null, int page = 1) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != affiliateId.ToString())
        return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff")
        return Results.Forbid();
    var result = await auditLogService.GetLogsAsync(affiliateId, entityType, entityId, page);
    return Results.Ok(result);
});

// ============ METRICS ENDPOINTS ============
app.MapGet("/api/affiliates/{affiliateId:guid}/metrics", async (IMetricsService metricsService, Guid affiliateId) =>
{
    var result = await metricsService.GetMetricsAsync(affiliateId);
    return Results.Ok(result);
});

app.MapGet("/api/metrics/overview", async (ILeadService leadService) =>
{
    var result = await leadService.GetOverviewMetricsAsync();
    return Results.Ok(result);
});

// ============ LEAD ENDPOINTS ============
app.MapPost("/api/leads/properties", async (ILeadService leadService, Lead lead) =>
{
    var result = await leadService.CreatePropertyLeadAsync(lead);
    return Results.Created($"/api/leads/properties/{result.Id}", result);
});

app.MapPost("/api/leads/cirisonic", async (ILeadService leadService, Lead lead) =>
{
    var result = await leadService.CreateCirisonicLeadAsync(lead);
    return Results.Created($"/api/leads/cirisonic/{result.Id}", result);
});

// ============ ONBOARDING ============
app.MapPost("/api/onboarding", async (HttpContext ctx, IOnboardingService onboardingService, OnboardingRequest request) =>
{
    var sub = ctx.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    var email = ctx.User.FindFirst("email")?.Value ?? string.Empty;

    try
    {
        var result = await onboardingService.OnboardAsync(sub, email, request);
        return Results.Created($"/api/public/affiliates/{result.Slug}", result);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "ALREADY_ONBOARDED", message = ex.Message } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

// ============ AFFILIATE PROFILE UPDATE ============
// GET del perfil para el panel del dueño: lo mismo que /api/public/affiliates/{slug} pero sin
// depender de Published. Diseño lo usa para cargar Contenido aunque el espacio esté despublicado.
app.MapGet("/api/affiliates/{id}/profile", async (HttpContext ctx, IPublicCatalogService catalogService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    var profile = await catalogService.GetAffiliateProfileForOwnerAsync(id);
    return profile is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } })
        : Results.Ok(profile);
});

app.MapMethods("/api/affiliates/{id}/profile", new[] { "PATCH" },
    async (HttpContext ctx, IAffiliateService affiliateService,
           Guid id, UpdateAffiliateProfileRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        var profile = await affiliateService.UpdateProfileAsync(id, request);
        if (profile is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });

        return Results.Ok(profile);
    }
    catch (InvalidOperationException ex) when (ex.Message == PlanLimitService.TrialExpiredMessage)
    {
        return Results.Json(new { error = new { code = "TRIAL_EXPIRED", message = ex.Message } },
            statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

// ============ AFFILIATE CONTENT UPDATE (ProcessSteps/Faq/Horario) ============
app.MapMethods("/api/affiliates/{id}/content", new[] { "PATCH" },
    async (HttpContext ctx, IAffiliateService affiliateService,
           Guid id, UpdateAffiliateContentRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        var content = await affiliateService.UpdateContentAsync(id, request);
        if (content is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });

        return Results.Ok(content);
    }
    catch (InvalidOperationException ex) when (ex.Message == PlanLimitService.TrialExpiredMessage)
    {
        return Results.Json(new { error = new { code = "TRIAL_EXPIRED", message = ex.Message } },
            statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

// ============ BILLING (Stripe checkout) ============
app.MapPost("/api/affiliates/{id}/billing/checkout-session", async (
    HttpContext ctx, IStripeBillingService billingService,
    Guid id, CreateCheckoutSessionRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        var session = await billingService.CreateCheckoutSessionAsync(id, request);
        return Results.Ok(session);
    }
    catch (InvalidOperationException ex) when (ex.Message == StripeBillingService.AlreadySubscribedMessage)
    {
        return Results.Conflict(new { error = new { code = "ALREADY_SUBSCRIBED", message = ex.Message } });
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (Stripe.StripeException ex)
    {
        return Results.Json(new { error = new { code = "STRIPE_ERROR", message = ex.Message } }, statusCode: 502);
    }
});

// Plan, estado, pantallas (incluidas/extra/usadas) y precios vigentes — sección "Plan" del dashboard.
app.MapGet("/api/affiliates/{id}/billing/summary", async (
    HttpContext ctx, IStripeBillingService billingService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        return Results.Ok(await billingService.GetSummaryAsync(id));
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// Cambia la cantidad de pantallas extra de la suscripción (cobra el prorrateo al momento).
app.MapPut("/api/affiliates/{id}/billing/extra-screens", async (
    HttpContext ctx, IStripeBillingService billingService, Guid id, UpdateExtraScreensRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        return Results.Ok(await billingService.UpdateExtraScreensAsync(id, request.ExtraScreens));
    }
    catch (InvalidOperationException ex) when (ex.Message == StripeBillingService.NoSubscriptionMessage)
    {
        return Results.Json(new { error = new { code = "NO_SUBSCRIPTION", message = ex.Message } }, statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (Stripe.StripeException ex)
    {
        return Results.Json(new { error = new { code = "STRIPE_ERROR", message = ex.Message } }, statusCode: 502);
    }
});

app.MapPost("/api/affiliates/{id}/billing/portal-session", async (
    HttpContext ctx, IStripeBillingService billingService,
    Guid id, CreatePortalSessionRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        var session = await billingService.CreatePortalSessionAsync(id, request.ReturnUrl);
        return Results.Ok(session);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// ============ STRIPE CONNECT (afiliado recibe pagos de SUS clientes) ============
// Distinto de /billing arriba: eso es la suscripción MaalCa→afiliado. Esto es la cuenta
// donde el afiliado cobra a sus propios clientes (tarjeta/Apple Pay/Google Pay).
app.MapPost("/api/affiliates/{id}/connect/onboarding-link", async (
    HttpContext ctx, IStripeConnectService connectService,
    Guid id, CreateConnectOnboardingLinkRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        var link = await connectService.CreateOnboardingLinkAsync(id, request);
        return Results.Ok(link);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = new { code = "MISSING_COUNTRY", message = ex.Message } });
    }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "STRIPE_ERROR", message = ex.Message } });
    }
});

app.MapGet("/api/affiliates/{id}/connect/status", async (
    HttpContext ctx, IStripeConnectService connectService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var status = await connectService.GetStatusAsync(id);
        return Results.Ok(status);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

// ============ ORDERS (panel admin del afiliado) ============
app.MapGet("/api/affiliates/{id}/orders", async (
    HttpContext ctx, IOrderService orderService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var orders = await orderService.GetOrdersAsync(id);
    return Results.Ok(orders);
});

// POS (Etapa D, fase 1) — venta presencial registrada desde el dashboard, entra directo Paid.
// Staff SÍ puede operar el POS (es su trabajo del día a día en el mostrador), a diferencia de
// crear/editar pedidos completos a mano.
app.MapPost("/api/affiliates/{id:guid}/orders/pos", async (
    HttpContext ctx, IOrderService orderService, Guid id, CreatePosOrderRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var result = await orderService.CreatePosOrderAsync(id, request);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
        return Results.Created($"/api/affiliates/{id}/orders/{result.Id}", result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "VALIDATION", message = ex.Message } });
    }
});

// POS (Etapa D, fase 2) — cobro real con Stripe sin lector físico: genera un QR/link de
// Checkout que el cliente paga desde su propio teléfono. El pedido queda Pending; el POS se
// entera de que se pagó vía SignalR (OrdersHub), no por esta respuesta.
app.MapPost("/api/affiliates/{id:guid}/orders/pos/checkout", async (
    HttpContext ctx, IOrderService orderService, Guid id, CreatePosCheckoutRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var result = await orderService.CreatePosCheckoutAsync(id, request);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "VALIDATION", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "CONFLICT", message = ex.Message } });
    }
});

// Solicitud de módulo desde la vitrina de /space/{slug}/modules — cualquier staff con acceso al
// negocio puede pedir un módulo que no está activo. No es self-serve: se registra como nota CRM
// interna (misma tabla/endpoint que /ops/negocios/[id] ya lee) para que MaalCa decida precio y
// lo active manualmente desde el toggle que ya existe en /ops. Cero infraestructura nueva.
app.MapPost("/api/affiliates/{id:guid}/modules/request", async (
    HttpContext ctx, IPlatformAdminService opsService, Guid id, CreateAffiliateNoteRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    if (string.IsNullOrWhiteSpace(request.Text))
        return Results.BadRequest(new { error = new { code = "EMPTY_TEXT", message = "Falta el módulo solicitado." } });

    var email = ctx.User.FindFirst("email")?.Value ?? "";
    var note = await opsService.AddAffiliateNoteAsync(id, email, request.Text);
    return Results.Ok(note);
});

app.MapPatch("/api/affiliates/{id}/orders/{orderId}/status", async (
    HttpContext ctx, IOrderService orderService, Guid id, Guid orderId, UpdateOrderStatusRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var role = ctx.User.FindFirst("role")?.Value;
    if (role == "Staff")
        return Results.Forbid();

    try
    {
        var result = await orderService.UpdateStatusAsync(id, orderId, request.Status, request.EstimatedMinutes);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id}/orders/{orderId}/eta", async (
    HttpContext ctx, IOrderService orderService, Guid id, Guid orderId, SetOrderEtaRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var result = await orderService.SetEstimateAsync(id, orderId, request.Minutes);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id}/orders/{orderId}/acknowledge", async (
    HttpContext ctx, IOrderService orderService, Guid id, Guid orderId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var result = await orderService.AcknowledgeAsync(id, orderId);
    if (result is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } });
    return Results.Ok(result);
});

// "No vino": pedido para recoger que nunca buscaron (y deshacerlo si fue un error).
app.MapPatch("/api/affiliates/{id}/orders/{orderId}/no-show", async (
    HttpContext ctx, IOrderService orderService, Guid id, Guid orderId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    try
    {
        var result = await orderService.MarkNoShowAsync(id, orderId);
        return result is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } })
            : Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id}/orders/{orderId}/no-show", async (
    HttpContext ctx, IOrderService orderService, Guid id, Guid orderId, bool? reactivate) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    var result = await orderService.UndoNoShowAsync(id, orderId, reactivate ?? true);
    return result is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } })
        : Results.Ok(result);
});

// ── Tienda: listas de precio, envíos y despacho ─────────────────────────────────
// Mismo gating que /inventory: ser el afiliado activo; escribir además exige no ser Staff
// (el despacho sí lo puede hacer Staff: es operación diaria, como avanzar un pedido).
static bool IsActiveAffiliate(HttpContext ctx, Guid id) => ctx.User.FindFirst("active_affiliate_id")?.Value == id.ToString();
// Un usuario Staff solo opera las rutas donde él es el conductor (su ficha de Equipo se busca por correo).
// Dueño y gerente no tienen restricción. Allowed=false → Staff sin ficha de conductor.
static async Task<(bool Allowed, Guid? DriverId)> DriverScopeAsync(HttpContext ctx, IRouteService svc, Guid id)
{
    if (!IsStaff(ctx)) return (true, null);
    var driverId = await svc.FindDriverIdAsync(id, ctx.User.FindFirst("sub")?.Value, ctx.User.FindFirst("email")?.Value);
    return (driverId.HasValue, driverId);
}
static IResult InvalidInput(ArgumentException ex) => Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });

// ── Ajustes de cobros e impuestos (antigüedad de saldos, ITBIS). Solo dueño/gerente. ──
app.MapGet("/api/affiliates/{id:guid}/receivables-settings", async (HttpContext ctx, IReceivablesSettingsService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) || IsStaff(ctx) ? Results.Forbid() : Results.Ok(await svc.GetAsync(id)));

app.MapPut("/api/affiliates/{id:guid}/receivables-settings", async (HttpContext ctx, IReceivablesSettingsService svc, Guid id, ReceivablesSettingsDto request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.UpdateAsync(id, request)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// ── Registro de servicios (ver ServiceLog.cs). Configurar = dueño/gerente; contar = cualquiera del negocio (Staff incluido). ──
app.MapGet("/api/affiliates/{id:guid}/service-category-groups", async (HttpContext ctx, IServiceLogService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetGroupsAsync(id)));

app.MapPost("/api/affiliates/{id:guid}/service-category-groups", async (HttpContext ctx, IServiceLogService svc, Guid id, UpsertServiceCategoryGroupRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateGroupAsync(id, request);
        return Results.Created($"/api/affiliates/{id}/service-category-groups/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/service-category-groups/{groupId:guid}", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid groupId, UpsertServiceCategoryGroupRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateGroupAsync(id, groupId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/service-category-groups/{groupId:guid}", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid groupId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return await svc.DeleteGroupAsync(id, groupId) ? Results.NoContent() : Results.NotFound(); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/service-types", async (HttpContext ctx, IServiceLogService svc, Guid id, bool? activeOnly) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetTypesAsync(id, activeOnly ?? false)));

app.MapPost("/api/affiliates/{id:guid}/service-types", async (HttpContext ctx, IServiceLogService svc, Guid id, UpsertServiceTypeRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateTypeAsync(id, request);
        return Results.Created($"/api/affiliates/{id}/service-types/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/service-types/reorder", async (HttpContext ctx, IServiceLogService svc, Guid id, ReorderServiceTypesRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    await svc.ReorderTypesAsync(id, request.Ids ?? new List<Guid>());
    return Results.NoContent();
});

app.MapPut("/api/affiliates/{id:guid}/service-types/{typeId:guid}", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid typeId, UpsertServiceTypeRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateTypeAsync(id, typeId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/service-types/{typeId:guid}", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid typeId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteTypeAsync(id, typeId) ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/affiliates/{id:guid}/service-sessions", async (HttpContext ctx, IServiceLogService svc, Guid id, DateOnly? from, DateOnly? to, Guid? serviceTypeId) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetSessionsAsync(id, from, to, serviceTypeId)));

app.MapGet("/api/affiliates/{id:guid}/service-sessions/{sessionId:guid}", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid sessionId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetSessionAsync(id, sessionId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPost("/api/affiliates/{id:guid}/service-sessions", async (HttpContext ctx, IServiceLogService svc, Guid id, OpenServiceSessionRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    try { return Results.Ok(await svc.OpenSessionAsync(id, request, ctx.User.FindFirst("sub")?.Value)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/service-sessions/{sessionId:guid}/counts", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid sessionId, SaveServiceCountsRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    try
    {
        var result = await svc.SaveCountsAsync(id, sessionId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/service-sessions/{sessionId:guid}/close", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid sessionId, CloseServiceSessionRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    try
    {
        var result = await svc.CloseSessionAsync(id, sessionId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Borrar una sesión entera (un día mal abierto, o los datos demo) es corrección del historial: dueño/gerente.
app.MapDelete("/api/affiliates/{id:guid}/service-sessions/{sessionId:guid}", async (HttpContext ctx, IServiceLogService svc, Guid id, Guid sessionId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteSessionAsync(id, sessionId) ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/public/affiliates/{slug}/service-counters", async (IServiceLogService svc, string slug) =>
{
    var result = await svc.GetPublicCountersAsync(slug);
    return result is null ? Results.NotFound() : Results.Ok(result);
}).AllowAnonymous();

// ── Calidad del agua (Nueva Era): análisis de laboratorio y mantenimiento. Escribir = dueño/gerente, nunca Staff. ──
app.MapGet("/api/affiliates/{id:guid}/water-quality/summary", async (HttpContext ctx, IWaterQualityService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetSummaryAsync(id)));

app.MapGet("/api/affiliates/{id:guid}/water-quality/tests", async (HttpContext ctx, IWaterQualityService svc, Guid id, int? year = null) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetTestsAsync(id, year)));

app.MapPost("/api/affiliates/{id:guid}/water-quality/tests", async (HttpContext ctx, IWaterQualityService svc, Guid id, UpsertWaterQualityTestRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateTestAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/water-quality/tests/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/water-quality/tests/{testId:guid}", async (HttpContext ctx, IWaterQualityService svc, Guid id, Guid testId, UpsertWaterQualityTestRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateTestAsync(id, testId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/water-quality/tests/{testId:guid}", async (HttpContext ctx, IWaterQualityService svc, Guid id, Guid testId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteTestAsync(id, testId, ctx.User.FindFirst("sub")?.Value) ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/affiliates/{id:guid}/water-quality/maintenance", async (HttpContext ctx, IWaterQualityService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetMaintenanceAsync(id)));

app.MapPost("/api/affiliates/{id:guid}/water-quality/maintenance", async (HttpContext ctx, IWaterQualityService svc, Guid id, UpsertWaterMaintenanceRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateMaintenanceAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/water-quality/maintenance/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/water-quality/maintenance/{logId:guid}", async (HttpContext ctx, IWaterQualityService svc, Guid id, Guid logId, UpsertWaterMaintenanceRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateMaintenanceAsync(id, logId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/water-quality/maintenance/{logId:guid}", async (HttpContext ctx, IWaterQualityService svc, Guid id, Guid logId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteMaintenanceAsync(id, logId, ctx.User.FindFirst("sub")?.Value) ? Results.NoContent() : Results.NotFound();
});

// Página pública de transparencia (la que se abre desde el QR): proceso + análisis y mantenimientos marcados como públicos.
app.MapGet("/api/public/affiliates/{slug}/water-quality", async (IWaterQualityService svc, string slug) =>
{
    var result = await svc.GetPublicAsync(slug);
    return result is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } })
        : Results.Ok(result);
})
.AllowAnonymous();

// ── Gastos y utilidad mensual (Nueva Era, Fase 3). Todo es financiero: solo dueño/gerente, nunca Staff. ──
app.MapGet("/api/affiliates/{id:guid}/expenses", async (HttpContext ctx, IExpenseService svc, Guid id, DateOnly? from = null, DateOnly? to = null, string? category = null) =>
    !IsActiveAffiliate(ctx, id) || IsStaff(ctx) ? Results.Forbid() : Results.Ok(await svc.GetAsync(id, from, to, category)));

app.MapPost("/api/affiliates/{id:guid}/expenses", async (HttpContext ctx, IExpenseService svc, Guid id, UpsertExpenseRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.CreateAsync(id, request, ctx.User.FindFirst("sub")?.Value);
        return Results.Created($"/api/affiliates/{id}/expenses/{result.Id}", result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/expenses/{expenseId:guid}", async (HttpContext ctx, IExpenseService svc, Guid id, Guid expenseId, UpsertExpenseRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, expenseId, request, ctx.User.FindFirst("sub")?.Value);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// "Borrar" un gasto = desactivarlo (sale de los reportes, queda en el historial).
app.MapDelete("/api/affiliates/{id:guid}/expenses/{expenseId:guid}", async (HttpContext ctx, IExpenseService svc, Guid id, Guid expenseId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteAsync(id, expenseId, ctx.User.FindFirst("sub")?.Value) ? Results.NoContent() : Results.NotFound();
});

app.MapPost("/api/affiliates/{id:guid}/expenses/generate-recurring", async (HttpContext ctx, IExpenseService svc, Guid id, GenerateRecurringRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.GenerateRecurringAsync(id, request, ctx.User.FindFirst("sub")?.Value)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/reports/profit", async (HttpContext ctx, IExpenseService svc, Guid id, string month) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.GetProfitAsync(id, month)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/price-lists", async (HttpContext ctx, IPriceListService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetAllAsync(id)));

app.MapPost("/api/affiliates/{id:guid}/price-lists", async (HttpContext ctx, IPriceListService svc, Guid id, UpsertPriceListRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.CreateAsync(id, request)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/price-lists/{listId:guid}", async (HttpContext ctx, IPriceListService svc, Guid id, Guid listId, UpsertPriceListRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, listId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/price-lists/{listId:guid}", async (HttpContext ctx, IPriceListService svc, Guid id, Guid listId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteAsync(id, listId) ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/affiliates/{id:guid}/price-lists/{listId:guid}/preview", async (HttpContext ctx, IPriceListService svc, Guid id, Guid listId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.PreviewAsync(id, listId);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

// Clientes del negocio por lista de precios. listId vacío = todos, para el buscador al asignar.
app.MapGet("/api/affiliates/{id:guid}/price-lists/customers", async (HttpContext ctx, IPriceListService svc, Guid id, Guid? listId, string? q, int? take) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetCustomersAsync(id, listId, q, take ?? 200)));

app.MapGet("/api/affiliates/{id:guid}/price-lists/customer-counts", async (HttpContext ctx, IPriceListService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetCustomerCountsAsync(id)));

app.MapPost("/api/affiliates/{id:guid}/price-lists/{listId:guid}/customers", async (HttpContext ctx, IPriceListService svc, Guid id, Guid listId, AssignPriceListCustomersRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var changed = await svc.AssignCustomersAsync(id, listId, request);
        return changed is null ? Results.NotFound() : Results.Ok(new { changed });
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapGet("/api/affiliates/{id:guid}/shipping-methods", async (HttpContext ctx, IShippingService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.GetMethodsAsync(id)));

app.MapPost("/api/affiliates/{id:guid}/shipping-methods", async (HttpContext ctx, IShippingService svc, Guid id, UpsertShippingMethodRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.CreateAsync(id, request)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPut("/api/affiliates/{id:guid}/shipping-methods/{methodId:guid}", async (HttpContext ctx, IShippingService svc, Guid id, Guid methodId, UpsertShippingMethodRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, methodId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/shipping-methods/{methodId:guid}", async (HttpContext ctx, IShippingService svc, Guid id, Guid methodId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteAsync(id, methodId) ? Results.NoContent() : Results.NotFound();
});

app.MapPatch("/api/affiliates/{id:guid}/orders/{orderId:guid}/ship", async (HttpContext ctx, IOrderService orderService, Guid id, Guid orderId, MarkShippedRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    try
    {
        var result = await orderService.MarkShippedAsync(id, orderId, request.Carrier, request.TrackingNumber);
        return result is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } })
            : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Etiquetas con United Bridge (dashboard → Envíos → Etiquetas, y botón "Comprar etiqueta" en Pedidos).
// La API key nunca se devuelve. Comprar y guardar la cuenta quedan fuera del acceso de soporte.
app.MapGet("/api/affiliates/{id:guid}/carrier-account", async (HttpContext ctx, ICarrierService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    return Results.Ok(await svc.GetAccountAsync(id));
});

app.MapPut("/api/affiliates/{id:guid}/carrier-account", async (HttpContext ctx, ICarrierService svc, Guid id, UpsertCarrierAccountRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.UpsertAccountAsync(id, request)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Clover (solo lectura): conexión del negocio (Merchant ID + token cifrado) y resumen de ventas del local.
// El token nunca se devuelve. Conectar/desconectar queda fuera del acceso de soporte.
app.MapGet("/api/affiliates/{id:guid}/integrations/clover", async (HttpContext ctx, ICloverService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    return Results.Ok(await svc.GetConnectionAsync(id));
});

app.MapPut("/api/affiliates/{id:guid}/integrations/clover", async (HttpContext ctx, ICloverService svc, Guid id, ConnectCloverRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try { return Results.Ok(await svc.ConnectAsync(id, request)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/integrations/clover", async (HttpContext ctx, ICloverService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    await svc.DisconnectAsync(id);
    return Results.NoContent();
});

app.MapGet("/api/affiliates/{id:guid}/integrations/clover/sales", async (HttpContext ctx, ICloverService svc, Guid id, DateOnly? from, DateOnly? to) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
    var start = from ?? end.AddDays(-6);
    try { return Results.Ok(await svc.GetSalesReportAsync(id, start, end)); }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/orders/{orderId:guid}/label-quote", async (HttpContext ctx, ICarrierService svc, Guid id, Guid orderId, LabelRequest? request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.QuoteAsync(id, orderId, request?.WeightOz);
        return result is null ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } }) : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapPost("/api/affiliates/{id:guid}/orders/{orderId:guid}/label", async (HttpContext ctx, ICarrierService svc, Guid id, Guid orderId, LabelRequest? request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.BuyLabelAsync(id, orderId, request?.WeightOz);
        return result is null ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } }) : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Avisos del negocio (dashboard → Ajustes → Avisos): correo de avisos del dueño y modo prueba de 24 h.
app.MapGet("/api/affiliates/{id:guid}/notification-settings", async (HttpContext ctx, INotificationSettingsService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetAsync(id);
    return result is null ? Results.NotFound() : Results.Ok(result);
}).RequireAuthorization();

app.MapPut("/api/affiliates/{id:guid}/notification-settings", async (HttpContext ctx, INotificationSettingsService svc, Guid id, UpdateNotificationSettingsDto request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).RequireAuthorization();

// Impuesto de venta (dashboard → Pedidos → Impuesto).
app.MapGet("/api/affiliates/{id:guid}/tax-settings", async (HttpContext ctx, IOrderService orderService, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await orderService.GetTaxSettingsAsync(id);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPut("/api/affiliates/{id:guid}/tax-settings", async (HttpContext ctx, IOrderService orderService, Guid id, TaxSettingsDto request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await orderService.UpdateTaxSettingsAsync(id, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// ── Cuentas de clientes de la tienda (miembros/mayoristas) ───────────────────
// Cliente: /api/public/store/{slug}/... con el token de Supabase del cliente (el middleware solo pone sub + email).
static string? StoreUser(HttpContext ctx) => ctx.User.FindFirst("sub")?.Value;

app.MapGet("/api/public/store/{slug}/me", async (HttpContext ctx, IStoreAccountService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var me = await svc.GetMeAsync(slug, sub);
    return me is null ? Results.NotFound() : Results.Ok(me);
}).AllowAnonymous();

app.MapPatch("/api/public/store/{slug}/me", async (HttpContext ctx, IStoreAccountService svc, string slug, UpdateMyStoreProfileRequest request) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    try
    {
        var me = await svc.UpdateMyProfileAsync(slug, sub, request);
        return me is null ? Results.NotFound() : Results.Ok(me);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).AllowAnonymous();

app.MapPost("/api/public/store/{slug}/join", async (HttpContext ctx, IStoreAccountService svc, string slug, JoinStoreRequest request) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    try
    {
        var me = await svc.JoinAsync(slug, sub, ctx.User.FindFirst("email")?.Value ?? "", request);
        return me is null ? Results.NotFound() : Results.Ok(me);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).AllowAnonymous();

app.MapGet("/api/public/store/{slug}/prices", async (HttpContext ctx, IStoreAccountService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var prices = await svc.GetPricesAsync(slug, sub);
    return prices is null ? Results.NotFound() : Results.Ok(prices);
}).AllowAnonymous();

// ── Portal del cliente: su contrato, envases, saldo, facturas, pagos, entregas y próxima visita ──
app.MapGet("/api/public/store/{slug}/portal", async (HttpContext ctx, ICustomerPortalService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var portal = await svc.GetAsync(slug, sub);
    return portal is null ? Results.NotFound() : Results.Ok(portal);
}).AllowAnonymous();

app.MapGet("/api/public/store/{slug}/portal/contract", async (HttpContext ctx, ICustomerPortalService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var doc = await svc.GetContractDocumentAsync(slug, sub);
    return doc is null ? Results.NotFound() : Results.Ok(doc);
}).AllowAnonymous();

app.MapPost("/api/public/store/{slug}/portal/contract/accept", async (HttpContext ctx, ICustomerPortalService svc, string slug, AcceptContractRequest request) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    try
    {
        var result = await svc.AcceptContractAsync(slug, sub, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).AllowAnonymous();

// Mis cotizaciones: las que pidió el miembro con su cuenta (llave Proposal.StoreCustomerId). Un borrador no trae monto.
app.MapGet("/api/public/store/{slug}/quotes", async (HttpContext ctx, IStoreAccountService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var quotes = await svc.GetMyQuotesAsync(slug, sub);
    return quotes is null ? Results.NotFound() : Results.Ok(quotes);
}).AllowAnonymous();

app.MapGet("/api/public/store/{slug}/orders", async (HttpContext ctx, IStoreAccountService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var orders = await svc.GetMyOrdersAsync(slug, sub);
    return orders is null ? Results.NotFound() : Results.Ok(orders);
}).AllowAnonymous();

// Documentos públicos de lo que la cuenta compró o tiene instalado (ficha técnica, registro, certificado, manual).
app.MapGet("/api/public/store/{slug}/documents", async (HttpContext ctx, IStoreAccountService svc, string slug) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    var docs = await svc.GetMyDocumentsAsync(slug, sub);
    return docs is null ? Results.NotFound() : Results.Ok(docs);
}).AllowAnonymous();

// Mismo pedido que /api/public/affiliates/{slug}/orders, pero con sesión: el API aplica la lista del cliente.
app.MapPost("/api/public/store/{slug}/orders", async (HttpContext ctx, IOrderService orderService, string slug, CreateOrderRequest request) =>
{
    var sub = StoreUser(ctx);
    if (string.IsNullOrEmpty(sub)) return Results.Unauthorized();
    try
    {
        var result = await orderService.CreateOrderAsync(slug, request, sub);
        return result is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } })
            : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "STRIPE_ERROR", message = ex.Message } });
    }
}).AllowAnonymous();

// Carrito → solicitud de cotización (tienda en modo "quote" o "both"). Con o sin sesión de tienda: con sesión, los
// datos y la lista de precios salen de la cuenta del miembro.
app.MapPost("/api/public/store/{slug}/quote-requests", async (HttpContext ctx, IQuoteRequestService svc, string slug, CreateQuoteRequestDto request) =>
{
    try
    {
        var result = await svc.CreateAsync(slug, request, StoreUser(ctx));
        return result is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Tienda no encontrada." } })
            : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
}).AllowAnonymous();

// Dueño: miembros de su tienda y cómo se registran.
// Ficha del cliente (estadísticas, productos, cuenta mayorista), lista de precios para el POS y reporte por cliente.
app.MapGet("/api/affiliates/{id:guid}/customers/{customerId:guid}/insights", async (HttpContext ctx, IStoreAccountService svc, Guid id, Guid customerId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var dto = await svc.GetCustomerInsightsAsync(id, customerId);
    return dto is null ? Results.NotFound() : Results.Ok(dto);
});
app.MapPost("/api/affiliates/{id:guid}/customers/{customerId:guid}/clear-no-shows", async (HttpContext ctx, IStoreAccountService svc, Guid id, Guid customerId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    if (ctx.User.FindFirst("role")?.Value == "Staff") return Results.Forbid();
    return await svc.ClearCustomerNoShowsAsync(id, customerId) ? Results.NoContent() : Results.NotFound();
});
app.MapGet("/api/affiliates/{id:guid}/customers/{customerId:guid}/price-list", async (HttpContext ctx, IStoreAccountService svc, Guid id, Guid customerId) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var dto = await svc.GetCustomerPriceListAsync(id, customerId);
    return dto is null ? Results.NoContent() : Results.Ok(dto);
});
app.MapGet("/api/affiliates/{id:guid}/customers-report", async (HttpContext ctx, IStoreAccountService svc, Guid id, DateTime? from, DateTime? to) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return Results.Ok(await svc.GetSalesReportAsync(id, from, to));
});

app.MapGet("/api/affiliates/{id:guid}/store-customers", async (HttpContext ctx, IStoreAccountService svc, Guid id) =>
    !IsActiveAffiliate(ctx, id) ? Results.Forbid() : Results.Ok(await svc.ListAsync(id)));

app.MapPatch("/api/affiliates/{id:guid}/store-customers/{customerId:guid}", async (HttpContext ctx, IStoreAccountService svc, Guid id, Guid customerId, UpdateStoreCustomerRequest request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateAsync(id, customerId, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

app.MapDelete("/api/affiliates/{id:guid}/store-customers/{customerId:guid}", async (HttpContext ctx, IStoreAccountService svc, Guid id, Guid customerId) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    return await svc.DeleteAsync(id, customerId) ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/affiliates/{id:guid}/store-settings", async (HttpContext ctx, IStoreAccountService svc, Guid id) =>
{
    if (!IsActiveAffiliate(ctx, id)) return Results.Forbid();
    var result = await svc.GetSettingsAsync(id);
    return result is null ? Results.NotFound() : Results.Ok(result);
});

app.MapPut("/api/affiliates/{id:guid}/store-settings", async (HttpContext ctx, IStoreAccountService svc, Guid id, StoreSettingsDto request) =>
{
    if (!IsActiveAffiliate(ctx, id) || IsStaff(ctx)) return Results.Forbid();
    try
    {
        var result = await svc.UpdateSettingsAsync(id, request);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }
    catch (ArgumentException ex) { return InvalidInput(ex); }
});

// Reglas de confianza para "pagar al recoger" (dashboard → Pedidos).
app.MapGet("/api/affiliates/{id}/pickup-rules", async (
    HttpContext ctx, IOrderService orderService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    var rules = await orderService.GetPickupRulesAsync(id);
    return rules is null ? Results.NotFound() : Results.Ok(rules);
});

app.MapPut("/api/affiliates/{id}/pickup-rules", async (
    HttpContext ctx, IOrderService orderService, Guid id, PickupRulesDto request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    try
    {
        var rules = await orderService.UpdatePickupRulesAsync(id, request);
        return rules is null ? Results.NotFound() : Results.Ok(rules);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id}/orders/{orderId}/collect", async (
    HttpContext ctx, IOrderService orderService, Guid id, Guid orderId, CollectOrderPaymentRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var result = await orderService.CollectPaymentAsync(id, orderId, request.Method, request.Reference);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

// ============ EXTRAS DE MAALCA (PlatformAddOns) ============
// Público: lo que muestra /servicios. Ops: /ops/precios los edita sin desplegar.
app.MapGet("/api/public/platform-addons", async (IPlatformAddOnService addOns, HttpResponse response) =>
{
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(await addOns.GetPublicAsync());
})
.AllowAnonymous();

app.MapGet("/api/ops/platform-addons", async (HttpContext ctx, IPlatformAddOnService addOns) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await addOns.GetAllAsync());
});

app.MapPost("/api/ops/platform-addons", async (HttpContext ctx, IPlatformAddOnService addOns, UpsertPlatformAddOnRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        var created = await addOns.CreateAsync(request, ctx.User.FindFirst("email")?.Value);
        return Results.Created($"/api/ops/platform-addons/{created.Key}", created);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPut("/api/ops/platform-addons/{key}", async (HttpContext ctx, IPlatformAddOnService addOns, string key, UpsertPlatformAddOnRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        var updated = await addOns.UpdateAsync(key, request, ctx.User.FindFirst("email")?.Value);
        return updated is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Ese extra no existe." } })
            : Results.Ok(updated);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

// ============ PRECIOS POR MÓDULO Y NIVEL DE PAÍS (cotizador) ============
// Todo en USD. Fórmula en QuoteService/PricingEngine; se edita en /ops/precios sin desplegar.
static bool IsPlatformOwner(HttpContext ctx) =>
    ctx.User.FindFirst("platform_admin")?.Value == "true"
    && ctx.User.FindFirst("platform_role")?.Value == nameof(PlatformAdminRole.Owner);

// Público: libro de precios de /servicios con el nivel del país (?country=DO). Cacheado.
app.MapGet("/api/public/pricing", async (IQuoteService quotes, HttpResponse response, string? country) =>
{
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(await quotes.GetPublicPriceBookAsync(country));
})
.AllowAnonymous();

// Configuración de la fórmula: la ven Owner y Support, solo Owner la edita.
app.MapGet("/api/ops/pricing", async (HttpContext ctx, IQuoteService quotes) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await quotes.GetConfigAsync());
});

app.MapPut("/api/ops/pricing/modules", async (HttpContext ctx, IQuoteService quotes, UpdateModuleWeightsRequest request) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    try { await quotes.UpdateModuleWeightsAsync(request, ctx.User.FindFirst("email")?.Value); return Results.Ok(await quotes.GetConfigAsync()); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
});

app.MapPut("/api/ops/pricing/tiers", async (HttpContext ctx, IQuoteService quotes, UpdateTiersRequest request) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    try { await quotes.UpdateTiersAsync(request, ctx.User.FindFirst("email")?.Value); return Results.Ok(await quotes.GetConfigAsync()); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
});

app.MapPut("/api/ops/pricing/countries", async (HttpContext ctx, IQuoteService quotes, UpdateCountriesRequest request) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    try { await quotes.UpdateCountriesAsync(request, ctx.User.FindFirst("email")?.Value); return Results.Ok(await quotes.GetConfigAsync()); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
});

app.MapPut("/api/ops/pricing/settings", async (HttpContext ctx, IQuoteService quotes, PricingSettingsDto request) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    try { await quotes.UpdateSettingsAsync(request, ctx.User.FindFirst("email")?.Value); return Results.Ok(await quotes.GetConfigAsync()); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } }); }
});

// Cotizador (solo Owner, como la pestaña de /ops).
app.MapGet("/api/ops/affiliates/{affiliateId:guid}/quote", async (HttpContext ctx, IQuoteService quotes, Guid affiliateId) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    try { return Results.Ok(await quotes.ComputeForAffiliateAsync(affiliateId)); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } }); }
});

app.MapPost("/api/ops/quote", async (HttpContext ctx, IQuoteService quotes, QuoteSelectionRequest request) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    return Results.Ok(await quotes.ComputeForSelectionAsync(request));
});

app.MapPatch("/api/ops/affiliates/{affiliateId:guid}/corporate", async (HttpContext ctx, IQuoteService quotes, Guid affiliateId, SetCorporateRequest request) =>
{
    if (!IsPlatformOwner(ctx)) return Results.Forbid();
    return await quotes.SetCorporateAsync(affiliateId, request)
        ? Results.Ok(new { isCorporate = request.IsCorporate, locations = Math.Clamp(request.Locations, 1, 50) })
        : Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Ese negocio no existe." } });
});

// Precio del botón "Mejorar" del dashboard (por el país del negocio).
app.MapGet("/api/affiliates/{id}/billing/upgrade-price", async (HttpContext ctx, IQuoteService quotes, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();
    try { return Results.Ok(await quotes.GetUpgradePriceAsync(id)); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } }); }
});

// ============ SITE CONTENT (copy de maalca.com editable desde /ops/sitio) ============
// Overrides del copy del sitio. Sin filas = la web usa sus textos por defecto. Es el antídoto
// al "cuchillo de palo": MaalCa edita su propio contenido como un afiliado edita el suyo.
app.MapGet("/api/public/site-content", async (IPlatformContentService content, HttpResponse response) =>
{
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(await content.GetAllAsync());
})
.AllowAnonymous();

app.MapGet("/api/ops/site-content", async (HttpContext ctx, IPlatformContentService content) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await content.GetAllAsync());
});

app.MapPut("/api/ops/site-content/{key}", async (HttpContext ctx, IPlatformContentService content, string key, UpsertSiteContentRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        var saved = await content.UpsertAsync(key, request, ctx.User.FindFirst("email")?.Value);
        // saved == null => se borró el override (ambos idiomas vacíos): la clave vuelve a su default.
        return Results.Ok(new { key, es = saved?.Es, en = saved?.En, cleared = saved is null });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/ops/site-content/{key}", async (HttpContext ctx, IPlatformContentService content, string key) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    await content.DeleteAsync(key);
    return Results.NoContent();
});

// ============ LEVANTAMIENTOS DE PROSPECTOS (/ops/levantamientos → /levantamiento/{token}) ============
// MaalCa arma la lista de preguntas en /ops y comparte el enlace; el prospecto responde sin login.
// Lectura y edición: cualquier admin de plataforma (Owner o Support — es trabajo de soporte).
// Borrar: solo Owner, mismo criterio que el resto de acciones destructivas de /ops.

app.MapGet("/api/ops/intakes", async (HttpContext ctx, IProspectIntakeService intakes) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    return Results.Ok(await intakes.GetAllAsync());
});

app.MapGet("/api/ops/intakes/{id:guid}", async (HttpContext ctx, IProspectIntakeService intakes, Guid id) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    var intake = await intakes.GetAsync(id);
    return intake is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Levantamiento no encontrado." } })
        : Results.Ok(intake);
});

app.MapPost("/api/ops/intakes", async (HttpContext ctx, IProspectIntakeService intakes, UpsertProspectIntakeRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        var created = await intakes.CreateAsync(request, ctx.User.FindFirst("email")?.Value ?? "");
        return Results.Created($"/api/ops/intakes/{created.Id}", created);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPut("/api/ops/intakes/{id:guid}", async (HttpContext ctx, IProspectIntakeService intakes, Guid id, UpsertProspectIntakeRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        var updated = await intakes.UpdateAsync(id, request);
        return updated is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Levantamiento no encontrado." } })
            : Results.Ok(updated);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/ops/intakes/{id:guid}/status", async (HttpContext ctx, IProspectIntakeService intakes, Guid id, SetProspectIntakeStatusRequest request) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    try
    {
        var updated = await intakes.SetStatusAsync(id, request.Status);
        return updated is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Levantamiento no encontrado." } })
            : Results.Ok(updated);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/ops/intakes/{id:guid}", async (HttpContext ctx, IProspectIntakeService intakes, Guid id) =>
{
    if (ctx.User.FindFirst("platform_admin")?.Value != "true")
        return Results.Forbid();
    if (ctx.User.FindFirst("platform_role")?.Value != nameof(PlatformAdminRole.Owner))
        return Results.Json(new { error = new { code = "OWNER_ONLY", message = "Solo un Owner puede borrar levantamientos." } }, statusCode: 403);
    return await intakes.DeleteAsync(id) ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/public/intakes/{token:guid}", async (IProspectIntakeService intakes, Guid token) =>
{
    var intake = await intakes.GetPublicAsync(token);
    return intake is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Formulario no encontrado." } })
        : Results.Ok(intake);
})
.AllowAnonymous();

// Autoguardado (submit=false) y envío final (submit=true). La web llama a través de su propia
// ruta, que manda X-Internal-Secret: solo entonces se devuelve a quién avisar (el correo del admin
// nunca sale hacia el navegador del prospecto).
app.MapPut("/api/public/intakes/{token:guid}/answers", async (HttpContext ctx, IProspectIntakeService intakes, Guid token, SaveProspectIntakeAnswersRequest request) =>
{
    try
    {
        var ip = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                 ?? ctx.Connection.RemoteIpAddress?.ToString();
        var result = await intakes.SaveAnswersAsync(token, request, ip);

        var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
        var trusted = !string.IsNullOrWhiteSpace(secret) && ctx.Request.Headers["X-Internal-Secret"].ToString() == secret;

        return Results.Ok(new
        {
            status = result.Status,
            lastSavedAt = result.LastSavedAt,
            submittedAt = result.SubmittedAt,
            questionCount = result.QuestionCount,
            answeredCount = result.AnsweredCount,
            notify = trusted && result.JustSubmitted
                ? new { id = result.Id, businessName = result.BusinessName, contactName = result.ContactName, to = result.CreatedByEmail }
                : null,
        });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Formulario no encontrado." } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "NOT_OPEN", message = ex.Message } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
})
.AllowAnonymous();

// ============ SCREEN ADS (comerciales del Menu Board — Fase 9 Etapa A) ============
app.MapGet("/api/affiliates/{id}/screen-ads", async (
    HttpContext ctx, IScreenAdService screenAdService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var ads = await screenAdService.GetAllAsync(id);
    return Results.Ok(ads);
});

app.MapPost("/api/affiliates/{id}/screen-ads", async (
    HttpContext ctx, IScreenAdService screenAdService, Guid id, CreateScreenAdRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var ad = await screenAdService.CreateAsync(id, request);
        return Results.Created($"/api/affiliates/{id}/screen-ads/{ad.Id}", ad);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id}/screen-ads/{adId}", async (
    HttpContext ctx, IScreenAdService screenAdService, Guid id, Guid adId, UpdateScreenAdRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var result = await screenAdService.UpdateAsync(id, adId, request);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Ad not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id}/screen-ads/{adId}", async (
    HttpContext ctx, IScreenAdService screenAdService, Guid id, Guid adId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var deleted = await screenAdService.DeleteAsync(id, adId);
    return deleted ? Results.NoContent() : Results.NotFound();
});

// ============ SCREENS (pantallas adicionales del Menu Board — Fase 9 Etapa B) ============
app.MapGet("/api/affiliates/{id}/screens", async (
    HttpContext ctx, IScreenService screenService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var screens = await screenService.GetAllAsync(id);
    return Results.Ok(screens);
});

app.MapPost("/api/affiliates/{id}/screens", async (
    HttpContext ctx, IScreenService screenService, Guid id, CreateScreenRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var screen = await screenService.CreateAsync(id, request);
        return Results.Created($"/api/affiliates/{id}/screens/{screen.Id}", screen);
    }
    catch (ScreenLimitException ex)
    {
        return Results.Json(new { error = new { code = "SCREEN_LIMIT_REACHED", message = ex.Message,
            allowance = ex.Allowance, used = ex.Used, requested = ex.Requested } }, statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id}/screens/{screenId}", async (
    HttpContext ctx, IScreenService screenService, Guid id, Guid screenId, UpdateScreenRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var result = await screenService.UpdateAsync(id, screenId, request);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Screen not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id}/screens/{screenId}", async (
    HttpContext ctx, IScreenService screenService, Guid id, Guid screenId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        await screenService.DeleteAsync(id, screenId);
        return Results.NoContent();
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Screen not found" } });
    }
});

// ============ SCREEN DEVICES (monitoreo: qué TVs están mostrando cada pantalla) ============
app.MapGet("/api/affiliates/{id}/screen-devices", async (HttpContext ctx, IScreenDeviceService devices, Guid id) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != id.ToString())
        return Results.Forbid();
    return Results.Ok(await devices.GetForAffiliateAsync(id));
});

// Comando a distancia para una TV ("reload" | "identify"): la TV lo recoge en su próxima señal (≤ 1 min).
app.MapPost("/api/affiliates/{id}/screen-devices/{deviceRowId}/command", async (
    HttpContext ctx, IScreenDeviceService devices, Guid id, Guid deviceRowId, ScreenDeviceCommandRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != id.ToString())
        return Results.Forbid();
    return await devices.SetCommandAsync(id, deviceRowId, request.Command) ? Results.NoContent() : Results.NotFound();
});

// Retirar (o reactivar) una TV: deja de vigilarse y de alertar. Reversible; no borra nada.
app.MapPut("/api/affiliates/{id}/screen-devices/{deviceRowId}/archived", async (
    HttpContext ctx, IScreenDeviceService devices, Guid id, Guid deviceRowId, ScreenDeviceArchiveRequest request) =>
{
    if (ctx.User.FindFirst("active_affiliate_id")?.Value != id.ToString())
        return Results.Forbid();
    return await devices.SetArchivedAsync(id, deviceRowId, request.Archived) ? Results.NoContent() : Results.NotFound();
});

// ============ SCREEN WALLS (muros de pantallas sincronizadas) ============
app.MapGet("/api/affiliates/{id}/screen-walls", async (
    HttpContext ctx, IScreenWallService wallService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    return Results.Ok(await wallService.GetAllAsync(id));
});

app.MapPost("/api/affiliates/{id}/screen-walls", async (
    HttpContext ctx, IScreenWallService wallService, Guid id, CreateScreenWallRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var wall = await wallService.CreateAsync(id, request);
        return Results.Created($"/api/affiliates/{id}/screen-walls/{wall.Id}", wall);
    }
    catch (ScreenLimitException ex)
    {
        return Results.Json(new { error = new { code = "SCREEN_LIMIT_REACHED", message = ex.Message,
            allowance = ex.Allowance, used = ex.Used, requested = ex.Requested } }, statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPatch("/api/affiliates/{id}/screen-walls/{wallId}", async (
    HttpContext ctx, IScreenWallService wallService, Guid id, Guid wallId, UpdateScreenWallRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        return Results.Ok(await wallService.UpdateAsync(id, wallId, request));
    }
    catch (ScreenLimitException ex)
    {
        return Results.Json(new { error = new { code = "SCREEN_LIMIT_REACHED", message = ex.Message,
            allowance = ex.Allowance, used = ex.Used, requested = ex.Requested } }, statusCode: 402);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Wall not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapPut("/api/affiliates/{id}/screen-walls/{wallId}/slots", async (
    HttpContext ctx, IScreenWallService wallService, Guid id, Guid wallId, UpdateScreenWallSlotsRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        return Results.Ok(await wallService.UpdateSlotsAsync(id, wallId, request));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Wall not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id}/screen-walls/{wallId}", async (
    HttpContext ctx, IScreenWallService wallService, Guid id, Guid wallId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        await wallService.DeleteAsync(id, wallId);
        return Results.NoContent();
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Wall not found" } });
    }
});

// ============ AFFILIATE EVENTS ============
app.MapPost("/api/affiliates/{id}/events", async (
    HttpContext ctx, ILogger<Program> logger, IMilestoneService milestones,
    Guid id, AffiliateEventRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var allowed = new HashSet<string> { "link_shared" };
    if (!allowed.Contains(request.Type))
        return Results.BadRequest(new { error = new { code = "INVALID_EVENT_TYPE", message = "Unsupported event type." } });

    logger.LogInformation("AffiliateEvent affiliate={AffiliateId} type={Type} metadata={@Metadata}",
        id, request.Type, request.Metadata);

    if (request.Type == MilestoneKeys.LinkShared)
        await milestones.MarkAsync(id, MilestoneKeys.LinkShared);

    return Results.NoContent();
});

// ============ CATALOG CRUD (dashboard) ============
app.MapGet("/api/affiliates/{id}/catalog-items", async (HttpContext ctx, ICatalogCrudService catalogCrud, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var items = await catalogCrud.GetItemsAsync(id);
    return Results.Ok(items);
});

app.MapGet("/api/affiliates/{id}/catalog-items/{itemId}", async (HttpContext ctx, ICatalogCrudService catalogCrud, Guid id, Guid itemId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var item = await catalogCrud.GetItemAsync(id, itemId);
    return item == null ? Results.NotFound() : Results.Ok(item);
});

app.MapPost("/api/affiliates/{id}/catalog-items", async (
    HttpContext ctx, ICatalogCrudService catalogCrud, IMilestoneService milestones,
    Guid id, CreateCatalogItemRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var item = await catalogCrud.CreateItemAsync(id, request);
        await milestones.MarkAsync(id, MilestoneKeys.FirstProductAdded,
            metadata: $$$"""{"itemId":"{{{item.Id}}}","source":"created"}""");
        return Results.Created($"/api/affiliates/{id}/catalog-items/{item.Id}", item);
    }
    catch (InvalidOperationException ex) when (ex.Message == PlanLimitService.TrialExpiredMessage)
    {
        return Results.Json(new { error = new { code = "TRIAL_EXPIRED", message = ex.Message } },
            statusCode: 402);
    }
    catch (InvalidOperationException ex) when (ex.Message.StartsWith("Plan limit"))
    {
        return Results.Json(new { error = new { code = "PLAN_LIMIT_REACHED", message = ex.Message } },
            statusCode: 402);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapMethods("/api/affiliates/{id}/catalog-items/{itemId}", new[] { "PATCH" },
    async (HttpContext ctx, ICatalogCrudService catalogCrud, IMilestoneService milestones,
           Guid id, Guid itemId, UpdateCatalogItemRequest request) =>
{
    var sub = ctx.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    try
    {
        var (item, wasDemo) = await catalogCrud.UpdateAsync(sub, id, itemId, request);

        if (wasDemo)
            await milestones.MarkAsync(id, MilestoneKeys.FirstProductAdded,
                metadata: $$$"""{"itemId":"{{{itemId}}}","source":"demo_edited"}""");

        return Results.Ok(item);
    }
    catch (UnauthorizedAccessException)
    {
        return Results.Forbid();
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
    catch (InvalidOperationException ex) when (ex.Message == PlanLimitService.TrialExpiredMessage)
    {
        return Results.Json(new { error = new { code = "TRIAL_EXPIRED", message = ex.Message } },
            statusCode: 402);
    }
    catch (InvalidOperationException ex) when (ex.Message.StartsWith("Plan limit"))
    {
        return Results.Json(new { error = new { code = "PLAN_LIMIT_REACHED", message = ex.Message } },
            statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id}/catalog-items/{itemId}", async (HttpContext ctx, ICatalogCrudService catalogCrud, Guid id, Guid itemId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var deleted = await catalogCrud.DeleteItemAsync(id, itemId);
    return deleted ? Results.NoContent() : Results.NotFound();
});

// ============ CANALES CRUD (dashboard) ============
app.MapGet("/api/affiliates/{id}/canales", async (HttpContext ctx, ICanalService canalService, Guid id) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var canales = await canalService.GetCanalesAsync(id);
    return Results.Ok(canales);
});

app.MapPost("/api/affiliates/{id}/canales", async (HttpContext ctx, ICanalService canalService, IMilestoneService milestones, Guid id, CreateCanalRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var canal = await canalService.CreateAsync(id, request);

        if (canal.Tipo == CanalTipo.WhatsApp.ToString() && canal.Activo)
            await milestones.MarkAsync(id, MilestoneKeys.WhatsAppConfigured);

        return Results.Created($"/api/affiliates/{id}/canales/{canal.Id}", canal);
    }
    catch (InvalidOperationException ex) when (ex.Message == PlanLimitService.TrialExpiredMessage)
    {
        return Results.Json(new { error = new { code = "TRIAL_EXPIRED", message = ex.Message } },
            statusCode: 402);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
});

app.MapMethods("/api/affiliates/{id}/canales/{canalId}", new[] { "PATCH" },
    async (HttpContext ctx, ICanalService canalService, Guid id, Guid canalId, UpdateCanalRequest request) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    try
    {
        var canal = await canalService.UpdateAsync(id, canalId, request);
        return canal == null ? Results.NotFound() : Results.Ok(canal);
    }
    catch (InvalidOperationException ex) when (ex.Message == PlanLimitService.TrialExpiredMessage)
    {
        return Results.Json(new { error = new { code = "TRIAL_EXPIRED", message = ex.Message } },
            statusCode: 402);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = ex.Message } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
});

app.MapDelete("/api/affiliates/{id}/canales/{canalId}", async (HttpContext ctx, ICanalService canalService, Guid id, Guid canalId) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var deleted = await canalService.DeleteAsync(id, canalId);
    return deleted ? Results.NoContent() : Results.NotFound();
});

// ============ METRICS (dashboard) ============
app.MapGet("/api/affiliates/{id}/metrics/detailed", async (HttpContext ctx, AppDbContext db, Guid id, int days = 30) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var effectiveDays = days > 0 ? days : 30;
    var startDate = DateTime.UtcNow.Date.AddDays(-(effectiveDays - 1));

    // Materialize raw events first — GroupBy with per-Tipo conditional counts on a
    // date-truncated key doesn't translate reliably to SQL, so aggregate in-memory instead.
    var rawEvents = await db.EventosInteraccion
        .Where(e => e.AffiliateId == id && e.CreatedAt >= startDate)
        .Select(e => new { e.CreatedAt, e.Tipo })
        .ToListAsync();

    var countsByDay = rawEvents
        .GroupBy(e => e.CreatedAt.Date)
        .ToDictionary(g => g.Key, g => (
            PageViews: g.Count(x => x.Tipo == EventoTipo.PageView),
            QrScans: g.Count(x => x.Tipo == EventoTipo.QrScan),
            CanalClicks: g.Count(x => x.Tipo == EventoTipo.CanalClick)));

    // Pedidos cobrados en el mismo rango (Paid + Preparing + Fulfilled: cocina avanza el pedido después
    // de pagarse, y al pasar a Preparing/Fulfilled dejaba de contar como ingreso) — mismo patrón que rawEvents arriba: se trae solo lo
    // necesario y se agrupa en memoria por fecha (evita repetir el problema de GroupBy+Date en SQL).
    var paidOrders = await db.Orders
        .Where(o => o.AffiliateId == id && (o.Status == OrderStatus.Paid || o.Status == OrderStatus.Preparing || o.Status == OrderStatus.Ready || o.Status == OrderStatus.Fulfilled) && o.CreatedAt >= startDate
            // Pedidos que se pagan en el local (PayAtPickup/PayAtTable): "Paid" = aceptado, no cobrado. Solo cuentan como ingreso al registrar el cobro.
            && (o.PaymentMethod == null || (o.PaymentMethod != "PayAtPickup" && o.PaymentMethod != "PayAtTable") || o.CollectedAt != null))
        .Select(o => new { o.CreatedAt, o.Total, o.Currency })
        .ToListAsync();

    var ordersByDay = paidOrders
        .GroupBy(o => o.CreatedAt.Date)
        .ToDictionary(g => g.Key, g => g.Count());

    var dailyCounts = new List<DailyCountDto>();
    for (var day = startDate; day <= DateTime.UtcNow.Date; day = day.AddDays(1))
    {
        countsByDay.TryGetValue(day, out var counts);
        ordersByDay.TryGetValue(day, out var ordersThatDay);
        dailyCounts.Add(new DailyCountDto(day.ToString("yyyy-MM-dd"),
            counts.PageViews, counts.QrScans, counts.CanalClicks, ordersThatDay));
    }

    var totalVisits = dailyCounts.Sum(d => d.PageViews);
    var totalRevenue = paidOrders.Sum(o => o.Total);
    var conversion = new ConversionSummaryDto(
        Visits: totalVisits,
        PaidOrders: paidOrders.Count,
        ConversionRatePct: totalVisits > 0 ? Math.Round(paidOrders.Count * 100m / totalVisits, 1) : 0,
        Revenue: totalRevenue,
        Currency: paidOrders.FirstOrDefault()?.Currency ?? "USD"
    );

    var canalClickCounts = await db.EventosInteraccion
        .Where(e => e.AffiliateId == id && e.Tipo == EventoTipo.CanalClick && e.CanalId != null && e.CreatedAt >= startDate)
        .GroupBy(e => e.CanalId!.Value)
        .Select(g => new { CanalId = g.Key, Clicks = g.Count() })
        .ToListAsync();

    var canales = await db.Canales
        .Where(c => c.AffiliateId == id)
        .ToDictionaryAsync(c => c.Id);

    var byCanal = canalClickCounts
        .Where(cc => canales.ContainsKey(cc.CanalId))
        .Select(cc => new CanalBreakdownDto(
            cc.CanalId, canales[cc.CanalId].Tipo.ToString(), canales[cc.CanalId].NombreVisible, cc.Clicks))
        .OrderByDescending(c => c.Clicks)
        .ToList();

    return Results.Ok(new DetailedMetricsResponse(dailyCounts, byCanal, conversion));
});

// Reportes ampliados de Estadísticas — ventas por día/canal/método de pago, top productos,
// clientes nuevos vs. recurrentes, estado de facturas, actividad del equipo. Complementa (no
// reemplaza) metrics/detailed, que se queda solo con visitas/QR/canales/conversión.
app.MapGet("/api/affiliates/{id}/metrics/reports", async (HttpContext ctx, AppDbContext db, Guid id, int days = 30) =>
{
    var activeAffiliate = ctx.User.FindFirst("active_affiliate_id")?.Value;
    if (activeAffiliate != id.ToString())
        return Results.Forbid();

    var effectiveDays = days > 0 ? days : 30;
    var startDate = DateTime.UtcNow.Date.AddDays(-(effectiveDays - 1));

    var paidOrders = await db.Orders
        .Where(o => o.AffiliateId == id && (o.Status == OrderStatus.Paid || o.Status == OrderStatus.Preparing || o.Status == OrderStatus.Ready || o.Status == OrderStatus.Fulfilled) && o.CreatedAt >= startDate)
        .Select(o => new { o.CreatedAt, o.Total, o.Currency, o.Channel, o.PaymentMethod, o.ItemsJson })
        .ToListAsync();

    // Ingresos por día — mismo patrón día-por-día que metrics/detailed (rellena huecos con 0 en
    // vez de saltarse días sin ventas, así el gráfico no distorsiona la escala).
    var revenueByDayMap = paidOrders
        .GroupBy(o => o.CreatedAt.Date)
        .ToDictionary(g => g.Key, g => (Revenue: g.Sum(x => x.Total), Count: g.Count()));
    var revenueByDay = new List<RevenueDayDto>();
    for (var day = startDate; day <= DateTime.UtcNow.Date; day = day.AddDays(1))
    {
        revenueByDayMap.TryGetValue(day, out var v);
        revenueByDay.Add(new RevenueDayDto(day.ToString("yyyy-MM-dd"), v.Revenue, v.Count));
    }

    // Top productos/servicios — ItemsJson es una copia congelada del carrito al momento del
    // pedido (ver Order.cs), se parsea en memoria porque no hay forma de agregar JSON en SQL
    // de forma portable entre el Postgres local y el de Railway.
    var itemTotals = new Dictionary<string, (int Qty, decimal Revenue)>();
    foreach (var order in paidOrders)
    {
        foreach (var item in JsonArrayField.Parse<OrderItemDto>(order.ItemsJson))
        {
            itemTotals.TryGetValue(item.Name, out var acc);
            itemTotals[item.Name] = (acc.Qty + item.Qty, acc.Revenue + item.Price * item.Qty);
        }
    }
    var topItems = itemTotals
        .Select(kv => new TopItemDto(kv.Key, kv.Value.Qty, kv.Value.Revenue))
        .OrderByDescending(t => t.Revenue)
        .Take(8)
        .ToList();

    var byChannel = paidOrders
        .GroupBy(o => o.Channel)
        .Select(g => new ChannelBreakdownDto(g.Key, g.Sum(x => x.Total), g.Count()))
        .OrderByDescending(c => c.Revenue)
        .ToList();

    var byPaymentMethod = paidOrders
        .Where(o => !string.IsNullOrEmpty(o.PaymentMethod))
        .GroupBy(o => o.PaymentMethod!)
        .Select(g => new PaymentMethodDto(g.Key, g.Count(), g.Sum(x => x.Total)))
        .OrderByDescending(p => p.Revenue)
        .ToList();

    // Clientes activos en el período: TotalVisits se incrementa al completar una visita (tarea
    // #245) — 1 sola visita total todavía es "nuevo", más de una ya es recurrente.
    var activeCustomers = await db.Customers
        .Where(c => c.AffiliateId == id && c.LastVisit != null && c.LastVisit >= startDate)
        .Select(c => c.TotalVisits)
        .ToListAsync();
    var customerSegment = new CustomerSegmentDto(
        NewCustomers: activeCustomers.Count(v => v <= 1),
        ReturningCustomers: activeCustomers.Count(v => v > 1)
    );

    // Snapshot completo de facturas — no se filtra por período: una factura Pendiente o Vencida
    // sigue siéndolo sin importar cuándo se emitió, cortar por fecha la haría desaparecer sola.
    var invoiceStatus = await db.Invoices
        .Where(i => i.AffiliateId == id)
        .GroupBy(i => i.Status)
        .Select(g => new { Status = g.Key, Count = g.Count(), Amount = g.Sum(i => i.Total) })
        .ToListAsync();

    // Actividad del equipo — citas completadas (Agenda) + turnos atendidos (Fila) por miembro,
    // en el mismo período. Solo aplica a negocios con esos módulos; si no hay datos la lista
    // sale vacía y el frontend oculta la sección.
    var completedAppointments = await db.Appointments
        .Where(a => a.AffiliateId == id && a.Status == "Completed" && a.AssignedToId != null && a.Date >= startDate)
        .Select(a => a.AssignedToId!.Value)
        .ToListAsync();
    var completedQueue = await db.QueueEntries
        .Where(q => q.AffiliateId == id && q.Status == "completed" && q.AssignedToId != null && q.CreatedAt >= startDate)
        .Select(q => q.AssignedToId!.Value)
        .ToListAsync();
    var staffCounts = completedAppointments.Concat(completedQueue)
        .GroupBy(memberId => memberId)
        .ToDictionary(g => g.Key, g => g.Count());
    var staffIds = staffCounts.Keys.ToList();
    var staffNames = staffIds.Count > 0
        ? await db.TeamMembers.Where(t => staffIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name)
        : new Dictionary<Guid, string>();
    var staffActivity = staffCounts
        .Select(kv => new StaffActivityDto(staffNames.TryGetValue(kv.Key, out var n) ? n : "—", kv.Value))
        .OrderByDescending(s => s.Count)
        .ToList();

    return Results.Ok(new BusinessReportsResponse(
        revenueByDay,
        topItems,
        byChannel,
        byPaymentMethod,
        customerSegment,
        invoiceStatus.Select(x => new InvoiceStatusDto(x.Status, x.Count, x.Amount)).ToList(),
        staffActivity,
        paidOrders.FirstOrDefault()?.Currency ?? "USD"
    ));
});

// ============ SPACE DASHBOARD AGGREGATOR ============
app.MapGet("/api/space/{slug}", async (
    HttpContext ctx,
    AppDbContext db,
    IMilestoneService milestones,
    string slug) =>
{
    var sub = ctx.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    var affiliate = await db.Affiliates
        .FirstOrDefaultAsync(a => a.Slug == slug);
    if (affiliate is null)
        return Results.NotFound();

    var userMap = await db.UserAffiliateMaps
        .FirstOrDefaultAsync(m => m.SupabaseUserId == sub && m.AffiliateId == affiliate.Id);
    if (userMap is null)
        return Results.Forbid();

    var items = affiliate.BusinessType switch
    {
        BusinessType.Restaurant or BusinessType.Creator or BusinessType.Publisher =>
            (await db.Products
                .Where(p => p.AffiliateId == affiliate.Id)
                .OrderBy(p => p.SortOrder)
                .ToListAsync())
                .Select(p => new SpaceItemDto(p.Id, p.Name, p.Category, p.IsDemo, p.Status == "Active", p.ImageUrl,
                    p.Description,
                    TokenList.Parse(p.Periods), TokenList.Parse(p.Flags), p.Featured, p.Popular,
                    p.Price, TokenList.Parse(p.WeekDays), p.NameEn, p.DescriptionEn, p.IsPubliclyVisible))
                .ToList(),

        BusinessType.Barber or BusinessType.Service or BusinessType.Professional or BusinessType.Community =>
            await db.Services
                .Where(s => s.AffiliateId == affiliate.Id)
                .OrderBy(s => s.SortOrder)
                .Select(s => new SpaceItemDto(s.Id, s.Name, s.Category, s.IsDemo, s.Status == "Active", s.ImageUrl,
                    s.Description,
                    new List<string>(), null, null, null, s.Price, null, null, null, s.IsPubliclyVisible))
                .ToListAsync(),

        BusinessType.Retail =>
            await db.InventoryItems
                .Where(i => i.AffiliateId == affiliate.Id)
                .OrderBy(i => i.SortOrder)
                .Select(i => new SpaceItemDto(i.Id, i.Name, i.Category, i.IsDemo, i.Status == "Active", i.ImageUrl,
                    i.Description,
                    new List<string>(), null, null, null, i.UnitPrice, null, null, null, i.IsPubliclyVisible, i.PriceOnRequest))
                .ToListAsync(),

        _ => new List<SpaceItemDto>()
    };

    var realCount = items.Count(i => !i.IsDemo);

    var canales = (await db.Canales
        .Where(c => c.AffiliateId == affiliate.Id && c.Activo)
        .OrderBy(c => c.Orden)
        .ToListAsync())
        .Select(c => new CanalDto(c.Id, c.Tipo.ToString(), c.Metodo.ToString(), c.ValorCrudo,
            c.EnlaceGenerado, c.NombreVisible, c.Verificado, c.Orden, c.Activo))
        .ToList();

    HashSet<string> completedKeys;
    try { completedKeys = await milestones.GetCompletedKeysAsync(affiliate.Id); }
    catch { completedKeys = new HashSet<string>(); }

    var eventCounts = await db.EventosInteraccion
        .Where(e => e.AffiliateId == affiliate.Id)
        .GroupBy(e => e.Tipo)
        .Select(g => new { Tipo = g.Key, Count = g.Count() })
        .ToDictionaryAsync(g => g.Tipo, g => g.Count);

    var visitasCount = eventCounts.GetValueOrDefault(EventoTipo.PageView);
    var escaneosQrCount = eventCounts.GetValueOrDefault(EventoTipo.QrScan);
    var clicsCanalesCount = eventCounts.GetValueOrDefault(EventoTipo.CanalClick);

    // Disponible = "this metric is tracked", not "count > 0" — all four are live and
    // tracked today, so 0 is a real, valid value (a brand-new affiliate with no
    // traffic yet) and must render as "0", not as "Próximamente" (which the frontend
    // reserves for genuinely unbuilt features). Was previously gating disponible on
    // count > 0, which made every one of these show "Próximamente" for any affiliate
    // with zero activity — indistinguishable from the feature not existing at all.
    var kpis = new KpisDto(
        Visitas: new KpiValueDto(visitasCount, true),
        ItemsPublicados: new KpiValueDto(realCount, true),
        EscaneosQr: new KpiValueDto(escaneosQrCount, true),
        ClicsCanales: new KpiValueDto(clicsCanalesCount, true));

    // Respeta la extensión/forzado manual del trial desde /ops (TrialOverrideEndsAt).
    DateTime? trialEndsAt = ModuleAccess.TrialEndsAt(affiliate);
    int? trialDaysRemaining = trialEndsAt is null
        ? null
        : Math.Max(0, (int)Math.Ceiling((trialEndsAt.Value - DateTime.UtcNow).TotalDays));

    return Results.Ok(new SpaceResponse(
        new BusinessDto(
            affiliate.Id, affiliate.Slug!, affiliate.Name,
            affiliate.BusinessType.ToString(),
            affiliate.Plan.ToString().ToLower(),
            affiliate.PlanStatus.ToString(),
            affiliate.WhatsApp, affiliate.PrimaryColor,
            affiliate.LogoUrl,
            affiliate.DescriptionEn,
            canales, await ModuleAccess.GetActiveModulesAsync(db, affiliate),
            JsonArrayField.Parse<ProcessStepDto>(affiliate.ProcessSteps),
            JsonArrayField.Parse<FaqItemDto>(affiliate.Faq),
            JsonArrayField.Parse<HorarioEntryDto>(affiliate.Horario),
            affiliate.Timezone,
            trialDaysRemaining, trialEndsAt, affiliate.Currency, affiliate.ZoomLink,
            affiliate.SecondaryColor, affiliate.AccentColor,
            JsonObjectField.Parse<Dictionary<string, MealPeriodRangeDto>>(affiliate.MealPeriodHours),
            JsonObjectField.Parse<Dictionary<string, CategoryTranslationDto>>(affiliate.CategoryTranslations),
            affiliate.Language,
            PublicCatalogService.ParseSpanishFlag(affiliate.Settings),
            ModuleAccess.PublicTierName(ModuleAccess.GetEffectiveTier(affiliate)),
            await ModuleAccess.GetLockedModulesAsync(db, affiliate),
            ModuleAccess.GetScreenAllowance(affiliate),
            affiliate.StoreLayout == "marketplace" ? "marketplace" : "boutique",
            PublicCatalogService.ParseCoverDisplay(affiliate.Settings),
            StoreSaleModes.Normalize(affiliate.StoreSaleMode),
            affiliate.StoreQuoteShowPrices,
            affiliate.LanguagePolicy == "business" ? "business" : "visitor",
            string.IsNullOrWhiteSpace(affiliate.Country) ? null : affiliate.Country.Trim().ToUpperInvariant()),
        items, realCount,
        new ProgressDto(
            FirstProductAdded: completedKeys.Contains(MilestoneKeys.FirstProductAdded),
            CanalesConfigured: canales.Count > 0,
            LinkShared: completedKeys.Contains(MilestoneKeys.LinkShared)),
        kpis,
        userMap.Role.ToString(),
        userMap.IsImpersonation,
        userMap.ImpersonationExpiresAt,
        userMap.Profile));
});

// ============ AFFILIATE SLUG RESOLVER ============
app.MapGet("/api/affiliates/by-slug/{slug}", async (HttpContext ctx, AppDbContext db, string slug) =>
{
    var sub = ctx.User.FindFirst("sub")?.Value;
    if (string.IsNullOrEmpty(sub))
        return Results.Unauthorized();

    var affiliate = await db.Affiliates
        .Where(a => a.Slug == slug)
        .Select(a => new { a.Id, a.Slug, a.Name, a.Timezone })
        .FirstOrDefaultAsync();
    if (affiliate is null)
        return Results.NotFound();

    var hasAccess = await db.UserAffiliateMaps
        .AnyAsync(m => m.SupabaseUserId == sub && m.AffiliateId == affiliate.Id);
    if (!hasAccess)
        return Results.Forbid();

    return Results.Ok(new AffiliateSlugLookupDto(affiliate.Id, affiliate.Slug!, affiliate.Name, affiliate.Timezone));
});

// ============ PUBLIC CATALOG ENDPOINTS (no auth) ============
app.MapGet("/api/public/affiliates/featured", async (IPublicCatalogService catalogService, HttpResponse response) =>
{
    var result = await catalogService.GetFeaturedAffiliatesAsync();
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapGet("/api/public/affiliates/{slug}", async (IPublicCatalogService catalogService, string slug, HttpResponse response) =>
{
    var result = await catalogService.GetAffiliateBySlugAsync(slug);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapGet("/api/public/affiliates/{slug}/catalog", async (IPublicCatalogService catalogService, string slug, HttpResponse response, Guid? screenId) =>
{
    var result = await catalogService.GetCatalogAsync(slug, screenId);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

// Señal de vida del board (cada TV, cada minuto). Anónima como el catálogo; devuelve el comando
// pendiente para esa TV, si hay. Ver ScreenDevice / ScreenMonitorWorker.
app.MapPost("/api/public/affiliates/{slug}/screen-heartbeat", async (
    IScreenDeviceService devices, string slug, ScreenHeartbeatRequest request, HttpResponse response) =>
{
    response.Headers.CacheControl = "no-store";
    var result = await devices.HeartbeatAsync(slug, request);
    return result is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } })
        : Results.Ok(result);
})
.AllowAnonymous();

// Vitrina Comunidad — métricas públicas (comidas servidas del mes, costo promedio por plato
// para la calculadora de impacto). Solo devuelve algo si el afiliado es businessType Community.
app.MapGet("/api/public/affiliates/{slug}/community-metrics", async (ICommunityService communityService, string slug, HttpResponse response) =>
{
    var result = await communityService.GetPublicMetricsAsync(slug);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

// Vitrina Comunidad — proximos eventos/actividades publicados (modulo backlog 2026-09-25).
// Solo lo que ya paso (StartsAt en el pasado) o esta inactivo queda fuera; devuelve [] (no 404)
// para un afiliado que existe pero todavia no tiene actividades, a diferencia del 404 de arriba
// que es "este slug no existe".
app.MapGet("/api/public/affiliates/{slug}/activities", async (AppDbContext db, IActivityService activityService, ICommunitySignupService signupService, string slug, HttpResponse response) =>
{
    var affiliate = await db.Affiliates
        .Where(a => a.Slug == slug && a.Published)
        .Select(a => new { a.Id })
        .FirstOrDefaultAsync();
    if (affiliate is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });

    var result = await activityService.GetActivitiesAsync(affiliate.Id, upcomingOnly: true);
    // Cupo: spotsLeft = Capacity - inscritos (no cancelados); null = sin limite. La vitrina lo usa
    // para mostrar "quedan N lugares" / "cupo lleno" y ofrecer "Anotarme".
    var taken = await signupService.GetTakenByActivityAsync(result.Select(a => a.Id));
    var payload = result.Select(a => new
    {
        a.Id,
        a.Title,
        a.TitleEn,
        a.Description,
        a.DescriptionEn,
        a.Location,
        a.StartsAt,
        a.EndsAt,
        a.IsActive,
        a.ImageUrl,
        a.Capacity,
        SpotsLeft = a.Capacity.HasValue ? (int?)Math.Max(0, a.Capacity.Value - taken.GetValueOrDefault(a.Id)) : null,
    });
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(payload);
})
.AllowAnonymous();

// Vitrina Comunidad — programas activos publicados, ordenados por SortOrder (rediseno
// backlog 2026-09-26, reemplaza el catalog reusado -- ver comentario en CommunityProgram.cs).
app.MapGet("/api/public/affiliates/{slug}/programs", async (AppDbContext db, ICommunityProgramService programService, string slug, HttpResponse response) =>
{
    var affiliate = await db.Affiliates
        .Where(a => a.Slug == slug && a.Published)
        .Select(a => new { a.Id })
        .FirstOrDefaultAsync();
    if (affiliate is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });

    var result = await programService.GetProgramsAsync(affiliate.Id, activeOnly: true);
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

// Vitrina Dealer -- vehiculos publicos + config (moneda/millaje/reservados). Los vendidos y los ocultos
// nunca salen; los reservados solo si el dueno lo permite (se filtra en el servicio, no en la web).
app.MapGet("/api/public/affiliates/{slug}/dealer-vehicles", async (IVehicleListingService svc, string slug, HttpResponse response) =>
{
    var result = await svc.GetPublicAsync(slug);
    if (result is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

// Vitrina Dealer -- el cliente final deja su interes (financiamiento / vendo mi carro / prueba de manejo / consulta).
// El servicio valida contra la config del dueno y calcula la cuota; 429 = tope por hora del negocio.
app.MapPost("/api/public/affiliates/{slug}/dealer-leads", async (
    IVehicleLeadService svc, string slug, CreateVehicleLeadRequest request) =>
{
    try
    {
        return Results.Ok(await svc.CreatePublicAsync(slug, request));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    }
    catch (ArgumentException ex)
    {
        return InvalidInput(ex);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Json(new { error = new { code = "RATE_LIMITED", message = ex.Message } }, statusCode: StatusCodes.Status429TooManyRequests);
    }
})
.AllowAnonymous();

// Vitrina Comunidad — causas activas publicadas, ordenadas por SortOrder (antes venia embebido
// en /api/public/affiliates/{slug} y /catalog como campo Causas -- ver comentario en Causa.cs
// para el porque del cambio a tabla propia).
app.MapGet("/api/public/affiliates/{slug}/causas", async (AppDbContext db, ICausaService causaService, string slug, HttpResponse response) =>
{
    var affiliate = await db.Affiliates
        .Where(a => a.Slug == slug && a.Published)
        .Select(a => new { a.Id })
        .FirstOrDefaultAsync();
    if (affiliate is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });

    var result = await causaService.GetCausasAsync(affiliate.Id, activeOnly: true);
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

// ============ PUBLIC BOOKING (agenda pública, sin login) ============
app.MapGet("/api/public/affiliates/{slug}/team", async (IPublicBookingService bookingService, string slug, HttpResponse response) =>
{
    var result = await bookingService.GetPublicTeamAsync(slug);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=30";
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapGet("/api/public/affiliates/{slug}/services", async (IPublicBookingService bookingService, string slug, HttpResponse response) =>
{
    var result = await bookingService.GetPublicServicesAsync(slug);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=30";
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapGet("/api/public/affiliates/{slug}/busy-times", async (
    IPublicBookingService bookingService, string slug, DateTime date, HttpResponse response) =>
{
    var result = await bookingService.GetPublicBusyTimesAsync(slug, date);
    if (result == null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    // Sin cache-control largo: esto cambia cada vez que alguien reserva y queremos que el
    // próximo visitante vea el slot recién tomado, no una copia de hace un minuto.
    response.Headers.CacheControl = "public, max-age=5";
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapPost("/api/public/affiliates/{slug}/appointments", async (
    IPublicBookingService bookingService, string slug, CreatePublicAppointmentRequest request) =>
{
    try
    {
        var result = await bookingService.CreatePublicAppointmentAsync(slug, request);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "SLOT_TAKEN", message = ex.Message } });
    }
})
.AllowAnonymous();

app.MapPost("/api/public/affiliates/{slug}/queue", async (
    IPublicBookingService bookingService, string slug, CreatePublicQueueEntryRequest request) =>
{
    try
    {
        var result = await bookingService.CreatePublicQueueEntryAsync(slug, request);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
})
.AllowAnonymous();

// Vitrina Comunidad -- inscripcion publica de voluntarios (causas "time") y a eventos (con cupo).
app.MapPost("/api/public/affiliates/{slug}/signups", async (
    ICommunitySignupService signupService, string slug, CreatePublicSignupRequest request) =>
{
    try
    {
        var result = await signupService.CreatePublicAsync(slug, request);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
})
.AllowAnonymous();

app.MapPost("/api/public/affiliates/{slug}/reservations", async (
    IPublicBookingService bookingService, string slug, CreatePublicTableReservationRequest request) =>
{
    try
    {
        var result = await bookingService.CreatePublicTableReservationAsync(slug, request);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
})
.AllowAnonymous();

// ============ Tarea #246 — "Gestiona tu cita" público, sin login, por Token ============
// Mismo criterio de seguridad que /api/public/proposals/{token}: la posesión del GUID (no
// adivinable, viaja en el link del correo) es la autenticación.
app.MapGet("/api/public/appointments/{token:guid}", async (IPublicBookingService bookingService, Guid token) =>
{
    var result = await bookingService.GetPublicAppointmentByTokenAsync(token);
    if (result is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Cita no encontrada." } });
    return Results.Ok(result);
})
.AllowAnonymous();

app.MapPost("/api/public/appointments/{token:guid}/confirm", async (IPublicBookingService bookingService, Guid token) =>
{
    try
    {
        return Results.Ok(await bookingService.ConfirmPublicAppointmentAsync(token));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Cita no encontrada." } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "INVALID_STATE", message = ex.Message } });
    }
})
.AllowAnonymous();

app.MapPost("/api/public/appointments/{token:guid}/cancel", async (IPublicBookingService bookingService, Guid token) =>
{
    try
    {
        return Results.Ok(await bookingService.CancelPublicAppointmentAsync(token));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Cita no encontrada." } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "INVALID_STATE", message = ex.Message } });
    }
})
.AllowAnonymous();

app.MapPost("/api/public/appointments/{token:guid}/reschedule", async (IPublicBookingService bookingService, Guid token, ReschedulePublicAppointmentRequest request) =>
{
    try
    {
        return Results.Ok(await bookingService.ReschedulePublicAppointmentAsync(token, request.Date, request.Time));
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Cita no encontrada." } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = new { code = "SLOT_TAKEN", message = ex.Message } });
    }
})
.AllowAnonymous();

// ============ PUBLIC ORDER TRACKING (/t/{token}) ============
// Sin login: el token (128 bits aleatorios) es la credencial. Solo expone estado, platos y totales.
app.MapGet("/api/public/track/{token}", async (IOrderService orderService, string token) =>
{
    var result = await orderService.GetTrackingAsync(token);
    return result is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } })
        : Results.Ok(result);
})
.AllowAnonymous();

// El cliente decide pagar con tarjeta un pedido ya hecho (p. ej. eligió "pagar al recoger"): Checkout Session nueva.
app.MapPost("/api/public/track/{token}/pay", async (IOrderService orderService, string token, TrackingPayRequest request) =>
{
    try
    {
        var result = await orderService.CreateOnlinePaymentAsync(token, request.SuccessUrl, request.CancelUrl);
        return result is null
            ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } })
            : Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "STRIPE_ERROR", message = ex.Message } });
    }
})
.AllowAnonymous();

app.MapPost("/api/public/track/{token}/push", async (IOrderService orderService, string token, PushSubscribeRequest request) =>
{
    try
    {
        return await orderService.SubscribeTrackingPushAsync(token, request)
            ? Results.NoContent()
            : Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
})
.AllowAnonymous();

app.MapPost("/api/public/track/{token}/confirm", async (IOrderService orderService, string token, TrackingConfirmRequest request) =>
{
    var result = await orderService.ConfirmOnlinePaymentAsync(token, request.SessionId);
    return result is null
        ? Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } })
        : Results.Ok(result);
})
.AllowAnonymous();

// ============ PUBLIC ORDERS (storefront checkout) ============
app.MapPost("/api/public/affiliates/{slug}/orders", async (
    IOrderService orderService, string slug, CreateOrderRequest request) =>
{
    try
    {
        var result = await orderService.CreateOrderAsync(slug, request);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "STRIPE_ERROR", message = ex.Message } });
    }
})
.AllowAnonymous();

// Confirmación al volver del Checkout hospedado — ver nota en OrderService sobre por qué no
// hay webhook dedicado a esto todavía.
app.MapPost("/api/public/orders/{orderId}/confirm", async (
    IOrderService orderService, Guid orderId, ConfirmOrderRequest request) =>
{
    var result = await orderService.ConfirmCheckoutAsync(orderId, request.CheckoutSessionId);
    if (result is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Order not found" } });
    return Results.Ok(result);
})
.AllowAnonymous();

// ============ PUBLIC DONATIONS (Comunidad — cobro real via Stripe Connect) ============
// Mismo patron que PUBLIC ORDERS arriba: crea la donacion siempre (Pending), y ademas una
// Checkout Session direct-charge si el afiliado tiene Stripe Connect activo. Sin Connect
// activo, CheckoutUrl viene null y el storefront cae al link de WhatsApp existente.
app.MapPost("/api/public/affiliates/{slug}/donations", async (
    IDonationService donationService, string slug, CreateDonationRequest request) =>
{
    try
    {
        var result = await donationService.CreateDonationAsync(slug, request);
        if (result is null)
            return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "STRIPE_ERROR", message = ex.Message } });
    }
})
.AllowAnonymous();

// Vitrina Comunidad — total real recaudado este mes (Status=Paid), solo si el afiliado tiene
// Stripe Connect activo. RaisedThisMonth viene null si no lo tiene todavia -- el frontend cae
// al monto reportado a mano en Affiliate.CommunityImpact en ese caso, nunca a un $0 falso.
app.MapGet("/api/public/affiliates/{slug}/donations/summary", async (
    IDonationService donationService, string slug, HttpResponse response) =>
{
    var result = await donationService.GetPublicSummaryAsync(slug);
    if (result is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });
    response.Headers.CacheControl = "public, max-age=60";
    return Results.Ok(result);
})
.AllowAnonymous();

// QrScan/CanalClick/PageView are fired by anonymous visitors on the public page — they never
// carry a Supabase JWT, so they cannot go through the authenticated /api/affiliates/{id}/events route.
app.MapPost("/api/public/affiliates/{slug}/events", async (
    AppDbContext db, IInteractionEventService events, string slug, PublicInteractionEventRequest request) =>
{
    var affiliate = await db.Affiliates
        .Where(a => a.Slug == slug && a.Published)
        .Select(a => new { a.Id })
        .FirstOrDefaultAsync();
    if (affiliate is null)
        return Results.NotFound(new { error = new { code = "NOT_FOUND", message = "Affiliate not found" } });

    try
    {
        await events.RecordAsync(affiliate.Id, request.Type, request.CanalId);
        return Results.NoContent();
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = ex.Message } });
    }
})
.AllowAnonymous();

// ============ STRIPE WEBHOOK ============
// Bound to HttpContext only (no DTO parameter) so minimal-API does not attempt JSON
// model binding — Stripe's signature check requires the exact raw request body bytes.
app.MapPost("/api/webhooks/stripe", async (HttpContext ctx, IStripeBillingService billingService) =>
{
    using var reader = new StreamReader(ctx.Request.Body);
    var json = await reader.ReadToEndAsync();
    var signature = ctx.Request.Headers["Stripe-Signature"].ToString();

    try
    {
        await billingService.HandleWebhookEventAsync(json, signature);
        return Results.Ok();
    }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_SIGNATURE", message = ex.Message } });
    }
})
.AllowAnonymous();

// ============ STRIPE CONNECT WEBHOOK ============
// Endpoint separado del de facturación de arriba — Stripe Connect envía eventos de cuenta
// (account.updated, etc.) a una URL propia, configurada aparte en el Dashboard, con su
// propio signing secret (STRIPE_CONNECT_WEBHOOK_SECRET).
app.MapPost("/api/webhooks/stripe-connect", async (HttpContext ctx, IStripeConnectService connectService) =>
{
    using var reader = new StreamReader(ctx.Request.Body);
    var json = await reader.ReadToEndAsync();
    var signature = ctx.Request.Headers["Stripe-Signature"].ToString();

    try
    {
        await connectService.HandleWebhookEventAsync(json, signature);
        return Results.Ok();
    }
    catch (Stripe.StripeException ex)
    {
        return Results.BadRequest(new { error = new { code = "INVALID_SIGNATURE", message = ex.Message } });
    }
})
.AllowAnonymous();

// Modo de Stripe al arrancar (solo el prefijo de la llave, nunca el valor): confirma en los logs
// de Railway si producción cobra en test o live — ver maalca-web/docs/billing/stripe.md.
{
    var stripeKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY") ?? "";
    var stripeMode = stripeKey.StartsWith("sk_live_") || stripeKey.StartsWith("rk_live_") ? "LIVE"
        : stripeKey.StartsWith("sk_test_") || stripeKey.StartsWith("rk_test_") ? "TEST" : "SIN LLAVE";
    // Console directo: el nivel Info de la app está filtrado en producción (appsettings).
    // La cuenta (acct_…, no es secreta) dice a QUÉ entorno pertenece la llave: un sandbox de
    // Stripe tiene llaves propias, distintas del test mode clásico de la cuenta.
    var stripeAccount = "?";
    try
    {
        if (stripeKey.Length > 0)
            stripeAccount = new Stripe.AccountService(new Stripe.StripeClient(stripeKey)).GetSelf()?.Id ?? "?";
    }
    catch (Exception ex) { stripeAccount = $"error: {ex.Message}"; }
    Console.WriteLine($"Stripe: modo {stripeMode}, cuenta {stripeAccount}");
}

// Apply migrations + seed on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();

    // Fase 60 — panel de operaciones: siembra el primer admin de plataforma si la tabla está
    // vacía. SupabaseUserId="" hasta que esa persona inicie sesión con ese correo (mismo patrón
    // invite-claim que UserAffiliateMap) — ver PlatformAdminService.IsPlatformAdminAsync.
    if (!db.Set<PlatformAdmin>().Any())
    {
        db.Set<PlatformAdmin>().Add(new PlatformAdmin { SupabaseUserId = "", Email = "alejandropichardo85@gmail.com" });
        db.SaveChanges();
    }

    // Home nueva de maalca.com: textos iniciales de la maqueta, una sola vez y solo si nunca se configuró
    // nada en /ops/sitio. La home queda apagada (HomeV2) y la sección fiscal oculta. Ver PlatformSiteStarterContent.
    try
    {
        if (Maalca.Application.Services.PlatformSiteStarterContent.SeedIfEmptyAsync(db).GetAwaiter().GetResult())
            app.Logger.LogInformation("Contenido inicial de la home nueva sembrado (HomeV2 apagada).");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudo sembrar el contenido inicial de la home nueva; el API sigue arrancando.");
    }

    // Espacios demo por tipo para la home y los videos: al arrancar SOLO en staging (Railway pone
    // RAILWAY_ENVIRONMENT_NAME) o si se pide con Platform:SeedDemoSpaces=true. En producción se crean a mano
    // desde /ops/sitio (botón "Crear espacios demo"). Idempotente por tipo.
    try
    {
        var railwayEnv = Environment.GetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME");
        if (string.Equals(railwayEnv, "staging", StringComparison.OrdinalIgnoreCase)
            || app.Configuration.GetValue<bool>("Platform:SeedDemoSpaces"))
        {
            var demos = scope.ServiceProvider.GetRequiredService<Maalca.Application.Services.PlatformDemoSpaceService>();
            var result = demos.EnsureAsync().GetAwaiter().GetResult();
            app.Logger.LogWarning("Espacios demo: {Result}", string.Join(", ",
                result.Select(r => $"{r.BusinessType}={r.Slug}{(r.Created ? " (nuevo)" : "")}{(r.Linked ? " (enlazado)" : "")}")));
        }
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudieron crear los espacios demo; el API sigue arrancando.");
    }

    // Seed affiliates and users if DB is empty
    if (!db.Set<Affiliate>().Any())
    {
        var affiliates = new[]
        {
            // Pegote y Little Dominicana Restaurant son los dos casos reales mostrados en /casos y Home — Published=true.
            // El resto quedan como cuentas internas/demo, no expuestas públicamente todavía.
            new Affiliate { Id = Guid.Parse("a1000000-0000-0000-0000-000000000001"), Name = "Pegote Barbershop", Description = "Barbería premium", Modules = "appointments,payments,inventory,queue,team,products,campaigns", IsActive = true, Slug = "pegote-barber", BusinessType = BusinessType.Barber, Published = true, Address = "Elmira, NY", Plan = Plan.Entrepreneur, PlanStatus = PlanStatus.Active, PlanStartedAt = DateTime.UtcNow },
            new Affiliate { Id = Guid.Parse("a1000000-0000-0000-0000-000000000002"), Name = "BritoColor", Description = "Salón de belleza", Modules = "appointments,payments,inventory,team,products,campaigns", IsActive = true, Slug = "britocolor", Plan = Plan.Entrepreneur, PlanStatus = PlanStatus.Active, PlanStartedAt = DateTime.UtcNow },
            new Affiliate { Id = Guid.Parse("a1000000-0000-0000-0000-000000000003"), Name = "Little Dominicana Restaurant", Description = "Restaurante dominicano", Modules = "appointments,payments,inventory,team,products,campaigns", IsActive = true, Slug = "the-little-dominicana", BusinessType = BusinessType.Restaurant, Published = true, Address = "315 E Water St, Elmira NY 14901", Plan = Plan.Entrepreneur, PlanStatus = PlanStatus.Active, PlanStartedAt = DateTime.UtcNow },
            new Affiliate { Id = Guid.Parse("a1000000-0000-0000-0000-000000000004"), Name = "Dr. Pichardo", Description = "Consulta médica", Modules = "appointments,payments,team,campaigns", IsActive = true, Slug = "dr-pichardo", BusinessType = BusinessType.Professional },
            new Affiliate { Id = Guid.Parse("a1000000-0000-0000-0000-000000000005"), Name = "Masa Tina", Description = "Restaurante", Modules = "appointments,payments,inventory,team,products,campaigns", IsActive = true, Slug = "masa-tina", BusinessType = BusinessType.Restaurant },
            new Affiliate { Id = Guid.Parse("a1000000-0000-0000-0000-000000000006"), Name = "MaalCa LLC", Description = "Ecosistema creativo", Modules = "appointments,payments,inventory,team,products,campaigns", IsActive = true, Slug = "maalca-llc", BusinessType = BusinessType.Creator },
        };
        db.Set<Affiliate>().AddRange(affiliates);
        db.SaveChanges();

        var hashedDemo = BCrypt.Net.BCrypt.HashPassword("demo");
        var users = new[]
        {
            new User { Email = "admin@maalca.com",      PasswordHash = hashedDemo, FullName = "Admin MaalCa",    Role = "Admin",   AffiliateId = affiliates[0].Id, IsActive = true },
            new User { Email = "pegote@maalca.com",      PasswordHash = hashedDemo, FullName = "Pegote Team",     Role = "Manager", AffiliateId = affiliates[0].Id, IsActive = true },
            new User { Email = "britocolor@maalca.com",  PasswordHash = hashedDemo, FullName = "BritoColor Team", Role = "Manager", AffiliateId = affiliates[1].Id, IsActive = true },
            new User { Email = "tld@maalca.com",         PasswordHash = hashedDemo, FullName = "TLD Team",        Role = "Manager", AffiliateId = affiliates[2].Id, IsActive = true },
            new User { Email = "drpichardo@maalca.com",  PasswordHash = hashedDemo, FullName = "Dr. Pichardo",    Role = "Manager", AffiliateId = affiliates[3].Id, IsActive = true },
            new User { Email = "masatina@maalca.com",    PasswordHash = hashedDemo, FullName = "Masa Tina",       Role = "Manager", AffiliateId = affiliates[4].Id, IsActive = true },
        };
        db.Set<User>().AddRange(users);
        db.SaveChanges();

        // ===== PEGOTE BARBERSHOP DEMO DATA =====
        var pegoteId = affiliates[0].Id;

        // --- Customers ---
        var customers = new[]
        {
            new Customer { Id = Guid.Parse("c1000000-0000-0000-0000-000000000001"), AffiliateId = pegoteId, Name = "Carlos Méndez", Email = "carlos@email.com", Phone = "809-555-0101", Status = "Active", TotalVisits = 12 },
            new Customer { Id = Guid.Parse("c1000000-0000-0000-0000-000000000002"), AffiliateId = pegoteId, Name = "Miguel Ángel Torres", Email = "miguel@email.com", Phone = "809-555-0102", Status = "Active", TotalVisits = 8 },
            new Customer { Id = Guid.Parse("c1000000-0000-0000-0000-000000000003"), AffiliateId = pegoteId, Name = "José Ramírez", Email = "jose@email.com", Phone = "809-555-0103", Status = "Active", TotalVisits = 5 },
            new Customer { Id = Guid.Parse("c1000000-0000-0000-0000-000000000004"), AffiliateId = pegoteId, Name = "Luis Hernández", Email = "luis@email.com", Phone = "809-555-0104", Status = "Active", TotalVisits = 3 },
            new Customer { Id = Guid.Parse("c1000000-0000-0000-0000-000000000005"), AffiliateId = pegoteId, Name = "Pedro Santana", Email = "pedro@email.com", Phone = "809-555-0105", Status = "Active", TotalVisits = 15 },
            new Customer { Id = Guid.Parse("c1000000-0000-0000-0000-000000000006"), AffiliateId = pegoteId, Name = "Andrés Castillo", Email = "andres@email.com", Phone = "809-555-0106", Status = "Inactive", TotalVisits = 1 },
        };
        db.Customers.AddRange(customers);
        db.SaveChanges();

        // --- Services ---
        var services = new[]
        {
            new Maalca.Domain.Entities.Service { Id = Guid.Parse("51000000-0000-0000-0000-000000000001"), AffiliateId = pegoteId, Name = "Corte Clásico", Description = "Corte de cabello tradicional con tijera y máquina", Price = 15.00m, DurationMinutes = 30, Category = "Cortes", IsActive = true },
            new Maalca.Domain.Entities.Service { Id = Guid.Parse("51000000-0000-0000-0000-000000000002"), AffiliateId = pegoteId, Name = "Corte + Barba", Description = "Corte de cabello y perfilado de barba", Price = 25.00m, DurationMinutes = 45, Category = "Cortes", IsActive = true },
            new Maalca.Domain.Entities.Service { Id = Guid.Parse("51000000-0000-0000-0000-000000000003"), AffiliateId = pegoteId, Name = "Barba Completa", Description = "Afeitado y perfilado de barba con toalla caliente", Price = 12.00m, DurationMinutes = 20, Category = "Barba", IsActive = true },
            new Maalca.Domain.Entities.Service { Id = Guid.Parse("51000000-0000-0000-0000-000000000004"), AffiliateId = pegoteId, Name = "Diseño de Cejas", Description = "Perfilado y diseño de cejas masculinas", Price = 8.00m, DurationMinutes = 15, Category = "Extras", IsActive = true },
            new Maalca.Domain.Entities.Service { Id = Guid.Parse("51000000-0000-0000-0000-000000000005"), AffiliateId = pegoteId, Name = "Corte Premium", Description = "Corte + barba + cejas + masaje capilar", Price = 40.00m, DurationMinutes = 60, Category = "Premium", IsActive = true },
            new Maalca.Domain.Entities.Service { Id = Guid.Parse("51000000-0000-0000-0000-000000000006"), AffiliateId = pegoteId, Name = "Corte Infantil", Description = "Corte para niños menores de 12 años", Price = 10.00m, DurationMinutes = 20, Category = "Cortes", IsActive = true },
        };
        db.Services.AddRange(services);
        db.SaveChanges();

        // --- Team Members ---
        var team = new[]
        {
            new TeamMember { Id = Guid.Parse("b1000000-0000-0000-0000-000000000001"), AffiliateId = pegoteId, Name = "Danny Pegote", Email = "danny@pegote.com", Phone = "809-555-0201", Role = "Barbero Senior", Department = "Barbería", JoinDate = new DateTime(2020, 1, 15, 0, 0, 0, DateTimeKind.Utc), IsActive = true },
            new TeamMember { Id = Guid.Parse("b1000000-0000-0000-0000-000000000002"), AffiliateId = pegoteId, Name = "Ramón Cruz", Email = "ramon@pegote.com", Phone = "809-555-0202", Role = "Barbero", Department = "Barbería", JoinDate = new DateTime(2021, 6, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true },
            new TeamMember { Id = Guid.Parse("b1000000-0000-0000-0000-000000000003"), AffiliateId = pegoteId, Name = "Julio Reyes", Email = "julio@pegote.com", Phone = "809-555-0203", Role = "Barbero", Department = "Barbería", JoinDate = new DateTime(2022, 3, 10, 0, 0, 0, DateTimeKind.Utc), IsActive = true },
            new TeamMember { Id = Guid.Parse("b1000000-0000-0000-0000-000000000004"), AffiliateId = pegoteId, Name = "María López", Email = "maria@pegote.com", Phone = "809-555-0204", Role = "Recepcionista", Department = "Administración", JoinDate = new DateTime(2021, 9, 1, 0, 0, 0, DateTimeKind.Utc), IsActive = true },
        };
        db.TeamMembers.AddRange(team);
        db.SaveChanges();

        // --- Products ---
        var products = new[]
        {
            new Product { Id = Guid.Parse("d1000000-0000-0000-0000-000000000001"), AffiliateId = pegoteId, Name = "Pomada Mate", Description = "Pomada de acabado mate para cabello", Category = "Styling", Price = 12.99m, Stock = 25, Status = "Active" },
            new Product { Id = Guid.Parse("d1000000-0000-0000-0000-000000000002"), AffiliateId = pegoteId, Name = "Cera para Cabello", Description = "Cera moldeadora fijación fuerte", Category = "Styling", Price = 14.99m, Stock = 18, Status = "Active" },
            new Product { Id = Guid.Parse("d1000000-0000-0000-0000-000000000003"), AffiliateId = pegoteId, Name = "Aceite para Barba", Description = "Aceite hidratante y acondicionador de barba", Category = "Barba", Price = 18.99m, Stock = 30, Status = "Active" },
            new Product { Id = Guid.Parse("d1000000-0000-0000-0000-000000000004"), AffiliateId = pegoteId, Name = "Shampoo Anticaspa", Description = "Shampoo profesional anticaspa", Category = "Cuidado", Price = 9.99m, Stock = 40, Status = "Active" },
            new Product { Id = Guid.Parse("d1000000-0000-0000-0000-000000000005"), AffiliateId = pegoteId, Name = "Gel Fijación Extra", Description = "Gel de fijación extra fuerte", Category = "Styling", Price = 7.99m, Stock = 50, Status = "Active" },
        };
        db.Products.AddRange(products);
        db.SaveChanges();

        // --- Inventory Items ---
        var inventory = new[]
        {
            new InventoryItem { Id = Guid.Parse("e1000000-0000-0000-0000-000000000001"), AffiliateId = pegoteId, Name = "Cuchillas de afeitar", Category = "Consumibles", Quantity = 200, MinStock = 50, UnitPrice = 0.50m, Status = "Active" },
            new InventoryItem { Id = Guid.Parse("e1000000-0000-0000-0000-000000000002"), AffiliateId = pegoteId, Name = "Toallas desechables", Category = "Consumibles", Quantity = 500, MinStock = 100, UnitPrice = 0.15m, Status = "Active" },
            new InventoryItem { Id = Guid.Parse("e1000000-0000-0000-0000-000000000003"), AffiliateId = pegoteId, Name = "Spray desinfectante", Category = "Limpieza", Quantity = 15, MinStock = 5, UnitPrice = 8.99m, Status = "Active" },
            new InventoryItem { Id = Guid.Parse("e1000000-0000-0000-0000-000000000004"), AffiliateId = pegoteId, Name = "Capas de corte", Category = "Equipamiento", Quantity = 10, MinStock = 3, UnitPrice = 12.00m, Status = "Active" },
            new InventoryItem { Id = Guid.Parse("e1000000-0000-0000-0000-000000000005"), AffiliateId = pegoteId, Name = "Aftershave", Category = "Consumibles", Quantity = 8, MinStock = 3, UnitPrice = 15.00m, Status = "Active" },
        };
        db.InventoryItems.AddRange(inventory);
        db.SaveChanges();

        // --- Appointments (próximos días) ---
        var today = DateTime.UtcNow.Date;
        var appointments = new[]
        {
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[0].Id, ServiceId = services[1].Id, Date = today, Time = "09:00", Status = "Completed", AssignedToId = team[0].Id, Notes = "Cliente regular" },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[1].Id, ServiceId = services[0].Id, Date = today, Time = "10:00", Status = "Completed", AssignedToId = team[1].Id },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[2].Id, ServiceId = services[4].Id, Date = today, Time = "11:00", Status = "Scheduled", AssignedToId = team[0].Id },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[3].Id, ServiceId = services[2].Id, Date = today, Time = "14:00", Status = "Scheduled", AssignedToId = team[2].Id },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[4].Id, ServiceId = services[1].Id, Date = today.AddDays(1), Time = "09:30", Status = "Scheduled", AssignedToId = team[0].Id },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[0].Id, ServiceId = services[0].Id, Date = today.AddDays(1), Time = "11:00", Status = "Scheduled", AssignedToId = team[1].Id },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[1].Id, ServiceId = services[4].Id, Date = today.AddDays(2), Time = "10:00", Status = "Scheduled", AssignedToId = team[2].Id },
            new Appointment { Id = Guid.NewGuid(), AffiliateId = pegoteId, CustomerId = customers[3].Id, ServiceId = services[5].Id, Date = today.AddDays(-1), Time = "15:00", Status = "Completed", AssignedToId = team[1].Id },
        };
        db.Appointments.AddRange(appointments);
        db.SaveChanges();

        // --- Invoices ---
        var invoices = new[]
        {
            new Invoice { Id = Guid.Parse("f1000000-0000-0000-0000-000000000001"), AffiliateId = pegoteId, CustomerId = customers[0].Id, InvoiceNumber = "INV-2026-001", Subtotal = 25.00m, Tax = 1.75m, Total = 26.75m, Status = "Paid", IssueDate = today.AddDays(-7), PaidDate = today.AddDays(-7) },
            new Invoice { Id = Guid.Parse("f1000000-0000-0000-0000-000000000002"), AffiliateId = pegoteId, CustomerId = customers[1].Id, InvoiceNumber = "INV-2026-002", Subtotal = 40.00m, Tax = 2.80m, Total = 42.80m, Status = "Paid", IssueDate = today.AddDays(-5), PaidDate = today.AddDays(-5) },
            new Invoice { Id = Guid.Parse("f1000000-0000-0000-0000-000000000003"), AffiliateId = pegoteId, CustomerId = customers[4].Id, InvoiceNumber = "INV-2026-003", Subtotal = 52.99m, Tax = 3.71m, Total = 56.70m, Status = "Paid", IssueDate = today.AddDays(-3), PaidDate = today.AddDays(-2) },
            new Invoice { Id = Guid.Parse("f1000000-0000-0000-0000-000000000004"), AffiliateId = pegoteId, CustomerId = customers[2].Id, InvoiceNumber = "INV-2026-004", Subtotal = 15.00m, Tax = 1.05m, Total = 16.05m, Status = "Pending", IssueDate = today, DueDate = today.AddDays(30) },
            new Invoice { Id = Guid.Parse("f1000000-0000-0000-0000-000000000005"), AffiliateId = pegoteId, CustomerId = customers[3].Id, InvoiceNumber = "INV-2026-005", Subtotal = 25.00m, Tax = 1.75m, Total = 26.75m, Status = "Overdue", IssueDate = today.AddDays(-45), DueDate = today.AddDays(-15) },
        };
        db.Invoices.AddRange(invoices);
        db.SaveChanges();

        app.Logger.LogInformation("Seeded {Affiliates} affiliates, {Users} users, and Pegote demo data (customers, services, team, products, inventory, appointments, invoices)", affiliates.Length, users.Length);
    }
}

// Orquestador de agentes — endpoints de /api/ops/agents (ver Endpoints/AgentEndpoints.cs).
Maalca.Api.Endpoints.AgentEndpoints.MapAgentEndpoints(app);
Maalca.Api.Endpoints.WorkEndpoints.MapWorkEndpoints(app);
Maalca.Api.Endpoints.ReaderEndpoints.MapReaderEndpoints(app);
Maalca.Api.Endpoints.FiscalEndpoints.MapFiscalEndpoints(app);
Maalca.Api.Endpoints.IntegrationEndpoints.MapIntegrationEndpoints(app);
Maalca.Api.Endpoints.ProductDocumentEndpoints.MapProductDocumentEndpoints(app);
Maalca.Api.Endpoints.InventoryUnitEndpoints.MapInventoryUnitEndpoints(app);
Maalca.Api.Endpoints.EquipmentEndpoints.MapEquipmentEndpoints(app);
Maalca.Api.Endpoints.QualityEndpoints.MapQualityEndpoints(app);
Maalca.Api.Endpoints.WorkOrderEndpoints.MapWorkOrderEndpoints(app);
Maalca.Api.Endpoints.FleetEndpoints.MapFleetEndpoints(app);
Maalca.Api.Endpoints.FleetEndpoints.MapCrewSkillEndpoints(app);
Maalca.Api.Endpoints.FleetEndpoints.MapShipmentEndpoints(app);
Maalca.Api.Endpoints.RentalEndpoints.MapRentalEndpoints(app);
Maalca.Api.Endpoints.ExternalCheckoutEndpoints.MapExternalCheckoutEndpoints(app);
Maalca.Api.Endpoints.SupportEndpoints.MapSupportEndpoints(app);
Maalca.Api.Endpoints.ChangeHistoryEndpoints.MapChangeHistoryEndpoints(app);
Maalca.Api.Endpoints.AffiliateAddOnEndpoints.MapAffiliateAddOnEndpoints(app);
Maalca.Api.Endpoints.PlatformSettingsEndpoints.MapPlatformSettingsEndpoints(app);
Maalca.Api.Endpoints.PlatformSiteEndpoints.MapPlatformSiteEndpoints(app);
Maalca.Api.Endpoints.PrintSaleEndpoints.MapPrintSaleEndpoints(app);
Maalca.Api.Endpoints.EmbarquesEndpoints.MapEmbarquesEndpoints(app);
Maalca.Api.Endpoints.PickupEndpoints.MapPickupEndpoints(app);

app.MapGet("/health", () =>
{
    var sha = Environment.GetEnvironmentVariable("RAILWAY_GIT_COMMIT_SHA")?[..7] ?? "unknown";
    return Results.Ok(new { status = "healthy", sha, buildTime = DateTime.UtcNow.ToString("o") });
})
   .AllowAnonymous();

app.Run();

// Cuerpo del webhook interno de eventos de correo (los tipos van después de las top-level statements).
record EmailEventIn(string SvixId, string EventType, string? ResendEmailId, string? ToEmail,
    string? Subject, string? ClickedUrl, DateTime? OccurredAt);
