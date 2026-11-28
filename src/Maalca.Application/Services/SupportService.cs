using System.Text;
using System.Text.Json;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Maalca.Application.Services;

/// <summary>
/// Ver ISupportService y Domain/Entities/Support.cs.
///
/// Puntos del mes = suma de Weight de los tickets del negocio en ese Period que no son cotización ni
/// están cancelados. Tope = puntos del plan (Free→starter, Entrepreneur→growth, Enterprise→professional)
/// + puntos del add-on si el negocio tiene el soporte contratado: el extra "Soporte 24/7" activo en AffiliateAddOns
/// (llave PricingEngine.KeySupport), o Affiliate.IsCorporate, porque la cotización corporativa ya lo incluye. Se usa el plan PAGADO, no el nivel efectivo: un
/// trial no recibe el soporte de Professional.
///
/// Avisos: ticket nuevo o respuesta del negocio → Web Push a los colaboradores (al asignado si hay uno, si no
/// a todos). Respuesta pública de soporte o cambio de estado visible → aviso "support" al negocio
/// (campana + push del dueño, vía IOwnerNotificationService).
/// </summary>
public class SupportService : ISupportService
{
    private const int MaxSubject = 200;
    private const int MaxBody = 4000;

    private readonly AppDbContext _db;
    private readonly IOwnerNotificationService _ownerNotifications;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SupportService> _logger;

    public SupportService(AppDbContext db, IOwnerNotificationService ownerNotifications, IHttpClientFactory httpClientFactory, ILogger<SupportService> logger)
    {
        _db = db;
        _ownerNotifications = ownerNotifications;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    // ════════════════════════════ Negocio ════════════════════════════

    public async Task<SupportSpaceOverviewDto> GetSpaceOverviewAsync(Guid affiliateId)
    {
        var usage = await GetUsageAsync(affiliateId);
        var types = await _db.SupportRequestTypes.AsNoTracking()
            .Where(t => t.Active)
            .OrderBy(t => t.SortOrder).ThenBy(t => t.NameEs)
            .ToListAsync();
        var tickets = await SummaryQuery()
            .Where(t => t.AffiliateId == affiliateId)
            .OrderByDescending(t => t.LastActivityAt)
            .Take(50)
            .ToListAsync();
        return new SupportSpaceOverviewDto(usage, types.Select(ToDto).ToList(), tickets.Select(ToSummary).ToList());
    }

    public async Task<SupportTicketDetailDto> CreateFromSpaceAsync(Guid affiliateId, string userId, string? email, CreateSupportTicketRequest request)
    {
        var ticket = await CreateCoreAsync(affiliateId, request.TypeKey, request.Subject, request.Description, SupportChannels.Panel,
            Clip(request.ContextModule, 60), Clip(request.ContextPath, 300), userId, email, email);
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> GetForAffiliateAsync(Guid affiliateId, Guid ticketId)
    {
        var detail = await GetAsync(ticketId, includeInternal: false);
        if (detail.Ticket.AffiliateId != affiliateId) throw new KeyNotFoundException("Solicitud no encontrada.");
        return detail;
    }

    public async Task<SupportTicketDetailDto> AddCustomerMessageAsync(Guid affiliateId, Guid ticketId, string userId, string? email, SupportMessageRequest request)
    {
        var ticket = await _db.SupportTickets.FirstOrDefaultAsync(t => t.Id == ticketId && t.AffiliateId == affiliateId)
            ?? throw new KeyNotFoundException("Solicitud no encontrada.");
        var body = RequireText(request.Body, MaxBody, "Escribe un mensaje.");

        if (ticket.Status is SupportStatuses.Cancelled)
            throw new ArgumentException("Esta solicitud está cancelada. Crea una nueva.");

        _db.SupportTicketMessages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id, AuthorKind = "customer", AuthorUserId = userId, AuthorEmail = email, Body = body,
        });
        // Si estábamos esperando al cliente, o ya estaba resuelta y vuelve a escribir, se reabre.
        if (ticket.Status is SupportStatuses.WaitingCustomer or SupportStatuses.Resolved)
        {
            ticket.Status = SupportStatuses.InProgress;
            ticket.ResolvedAt = null;
        }
        Touch(ticket, email);
        await _db.SaveChangesAsync();

        await NotifyStaffAsync(ticket, $"#{ticket.Number}: el negocio respondió", Short(body), "reply");
        return await GetAsync(ticket.Id, includeInternal: false);
    }

    public async Task<SupportTicketDetailDto> CancelFromSpaceAsync(Guid affiliateId, Guid ticketId, string userId, string? email)
    {
        var ticket = await _db.SupportTickets.FirstOrDefaultAsync(t => t.Id == ticketId && t.AffiliateId == affiliateId)
            ?? throw new KeyNotFoundException("Solicitud no encontrada.");
        // Solo mientras nadie la ha tomado: después ya hay trabajo hecho y los puntos se quedan.
        if (ticket.Status != SupportStatuses.New)
            throw new ArgumentException("Ya estamos trabajando en esta solicitud; escríbenos si ya no la necesitas.");

        ticket.Status = SupportStatuses.Cancelled;
        AddSystemMessage(ticket, "Cancelada por el negocio.");
        Touch(ticket, email);
        await _db.SaveChangesAsync();
        return await GetAsync(ticket.Id, includeInternal: false);
    }

    // ════════════════════════════ MaalCa (/ops) ════════════════════════════

    public async Task<SupportOpsListDto> ListAsync(string adminUserId, string? status, bool mine, Guid? affiliateId)
    {
        var me = await _db.PlatformAdmins.AsNoTracking().Where(a => a.SupabaseUserId == adminUserId).Select(a => (Guid?)a.Id).FirstOrDefaultAsync();
        var now = DateTime.UtcNow;

        var q = SummaryQuery();
        if (affiliateId.HasValue) q = q.Where(t => t.AffiliateId == affiliateId.Value);
        if (mine) q = q.Where(t => me != null && t.AssignedAdminId == me);
        q = status switch
        {
            null or "" or "open" => q.Where(t => SupportStatuses.Open.Contains(t.Status)),
            "all" => q,
            "pending_weight" => q.Where(t => t.ProposedWeight != null),
            "escalated" => q.Where(t => t.Escalated && SupportStatuses.Open.Contains(t.Status)),
            _ when SupportStatuses.All.Contains(status) => q.Where(t => t.Status == status),
            _ => throw new ArgumentException("Estado inválido."),
        };

        // Primero lo que vence antes (los que no tienen tiempo garantizado al final), luego lo más reciente.
        var items = await q
            .OrderBy(t => t.DueAt == null)
            .ThenBy(t => t.DueAt)
            .ThenByDescending(t => t.LastActivityAt)
            .Take(200)
            .ToListAsync();

        var open = _db.SupportTickets.AsNoTracking().Where(t => SupportStatuses.Open.Contains(t.Status));
        var counts = new SupportTicketCountsDto(
            await open.CountAsync(t => t.Status == SupportStatuses.New),
            await open.CountAsync(t => t.Status == SupportStatuses.InProgress),
            await open.CountAsync(t => t.Status == SupportStatuses.WaitingCustomer),
            me == null ? 0 : await open.CountAsync(t => t.AssignedAdminId == me),
            await open.CountAsync(t => t.AssignedAdminId == null),
            await open.CountAsync(t => t.DueAt != null && t.DueAt < now && t.Status != SupportStatuses.WaitingCustomer),
            await _db.SupportTickets.CountAsync(t => t.ProposedWeight != null),
            await open.CountAsync(t => t.Escalated));

        return new SupportOpsListDto(items.Select(ToSummary).ToList(), counts);
    }

    public Task<SupportTicketDetailDto> GetAsync(Guid ticketId) => GetAsync(ticketId, includeInternal: true);

    public async Task<SupportTicketDetailDto> CreateFromOpsAsync(string adminUserId, string? email, OpsCreateSupportTicketRequest request)
    {
        var channel = string.IsNullOrWhiteSpace(request.Channel) ? SupportChannels.Ops : request.Channel.Trim().ToLowerInvariant();
        if (!SupportChannels.All.Contains(channel)) throw new ArgumentException("Canal inválido.");

        var ticket = await CreateCoreAsync(request.AffiliateId, request.TypeKey, request.Subject, request.Description, channel,
            null, null, requestedByUserId: null, requestedByEmail: null, actorEmail: email);

        // Quien lo registra se lo queda: suele ser quien habló con el cliente.
        var me = await _db.PlatformAdmins.FirstOrDefaultAsync(a => a.SupabaseUserId == adminUserId);
        if (me != null)
        {
            ticket.AssignedAdminId = me.Id;
            ticket.Status = SupportStatuses.InProgress;
            await _db.SaveChangesAsync();
        }
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> AddStaffMessageAsync(Guid ticketId, string adminUserId, string? email, SupportMessageRequest request)
    {
        var ticket = await LoadAsync(ticketId);
        var body = RequireText(request.Body, MaxBody, "Escribe un mensaje.");
        var isInternal = request.Internal == true;

        _db.SupportTicketMessages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id, AuthorKind = "staff", AuthorUserId = adminUserId, AuthorEmail = email, Body = body, Internal = isInternal,
        });

        if (!isInternal)
        {
            ticket.FirstResponseAt ??= DateTime.UtcNow;
            if (ticket.Status == SupportStatuses.New) ticket.Status = SupportStatuses.InProgress;
            // Responder sin dueño = tomarla.
            if (ticket.AssignedAdminId == null)
                ticket.AssignedAdminId = await _db.PlatformAdmins.Where(a => a.SupabaseUserId == adminUserId).Select(a => (Guid?)a.Id).FirstOrDefaultAsync();
        }
        Touch(ticket, email);
        await _db.SaveChangesAsync();

        if (!isInternal)
        {
            await _ownerNotifications.NotifyAsync(ticket.AffiliateId, "support",
                $"Soporte respondió tu solicitud #{ticket.Number}", Short(body),
                $"Support replied to your request #{ticket.Number}", Short(body),
                $"soporte?ticket={ticket.Id}", ticket.Id);
        }
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> SetStatusAsync(Guid ticketId, string adminUserId, string? email, SupportStatusRequest request)
    {
        var ticket = await LoadAsync(ticketId);
        var status = (request.Status ?? "").Trim().ToLowerInvariant();
        if (!SupportStatuses.All.Contains(status)) throw new ArgumentException("Estado inválido.");
        if (status == ticket.Status) return await GetAsync(ticket.Id);

        ticket.Status = status;
        ticket.ResolvedAt = status == SupportStatuses.Resolved ? DateTime.UtcNow : null;
        if (status is SupportStatuses.InProgress && ticket.AssignedAdminId == null)
            ticket.AssignedAdminId = await _db.PlatformAdmins.Where(a => a.SupabaseUserId == adminUserId).Select(a => (Guid?)a.Id).FirstOrDefaultAsync();

        AddSystemMessage(ticket, $"Estado: {StatusLabelEs(status)} ({email ?? "soporte"}).");
        Touch(ticket, email);
        await _db.SaveChangesAsync();

        if (status is SupportStatuses.Resolved or SupportStatuses.WaitingCustomer)
        {
            var (es, en) = status == SupportStatuses.Resolved
                ? ($"Tu solicitud #{ticket.Number} está resuelta", $"Your request #{ticket.Number} is resolved")
                : ($"Soporte necesita una respuesta tuya (#{ticket.Number})", $"Support needs your reply (#{ticket.Number})");
            await _ownerNotifications.NotifyAsync(ticket.AffiliateId, "support", es, ticket.Subject, en, ticket.Subject,
                $"soporte?ticket={ticket.Id}", ticket.Id);
        }
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> AssignAsync(Guid ticketId, string adminUserId, string? email, SupportAssignRequest request)
    {
        var ticket = await LoadAsync(ticketId);
        PlatformAdmin? target = null;
        if (request.ToMe == true)
            target = await _db.PlatformAdmins.FirstOrDefaultAsync(a => a.SupabaseUserId == adminUserId)
                ?? throw new ArgumentException("No estás en el equipo de MaalCa.");
        else if (request.AdminId.HasValue)
            target = await _db.PlatformAdmins.FirstOrDefaultAsync(a => a.Id == request.AdminId.Value)
                ?? throw new ArgumentException("Ese colaborador no existe.");

        ticket.AssignedAdminId = target?.Id;
        AddSystemMessage(ticket, target == null ? "Sin asignar." : $"Asignada a {target.Email}.");
        Touch(ticket, email);
        await _db.SaveChangesAsync();

        if (target != null && target.SupabaseUserId != adminUserId)
            await PushToAdminsAsync(new[] { target.Id }, $"Te asignaron la solicitud #{ticket.Number}", ticket.Subject, ticket.Id);
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> SetPriorityAsync(Guid ticketId, string? email, SupportPriorityRequest request)
    {
        var ticket = await LoadAsync(ticketId);
        var priority = (request.Priority ?? "").Trim().ToLowerInvariant();
        if (!SupportPriorities.All.Contains(priority)) throw new ArgumentException("Prioridad inválida.");
        ticket.Priority = priority;
        AddSystemMessage(ticket, $"Prioridad: {priority} ({email ?? "soporte"}).");
        Touch(ticket, email);
        await _db.SaveChangesAsync();
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> SetWeightAsync(Guid ticketId, string? email, bool isOwner, SupportWeightRequest request)
    {
        var ticket = await LoadAsync(ticketId);
        if (request.Weight < 0 || request.Weight > 100) throw new ArgumentException("El peso va de 0 a 100.");
        if (ticket.IsQuote) throw new ArgumentException("Una funcionalidad nueva se cotiza aparte; no lleva puntos.");
        if (request.Weight == ticket.Weight) return await GetAsync(ticket.Id);

        if (request.Weight > ticket.Weight || isOwner)
        {
            // Subir lo puede cualquiera del equipo; bajar directo, solo el Owner.
            AddSystemMessage(ticket, $"Peso: {ticket.Weight} → {request.Weight} ({email ?? "soporte"}).");
            ticket.Weight = request.Weight;
            ticket.ProposedWeight = null;
            ticket.ProposedWeightBy = null;
        }
        else
        {
            // Support no regala puntos: deja la propuesta para que el Owner la apruebe.
            ticket.ProposedWeight = request.Weight;
            ticket.ProposedWeightBy = email;
            AddSystemMessage(ticket, $"Propuesta de bajar el peso a {request.Weight} ({email ?? "soporte"}); espera aprobación.");
        }
        Touch(ticket, email);
        await _db.SaveChangesAsync();
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportTicketDetailDto> ResolveWeightProposalAsync(Guid ticketId, string? email, bool approve)
    {
        var ticket = await LoadAsync(ticketId);
        if (ticket.ProposedWeight == null) throw new ArgumentException("No hay una propuesta de peso pendiente.");

        if (approve)
        {
            AddSystemMessage(ticket, $"Peso aprobado: {ticket.Weight} → {ticket.ProposedWeight} ({email ?? "owner"}).");
            ticket.Weight = ticket.ProposedWeight.Value;
        }
        else
        {
            AddSystemMessage(ticket, $"Propuesta de peso rechazada; se queda en {ticket.Weight} ({email ?? "owner"}).");
        }
        ticket.ProposedWeight = null;
        ticket.ProposedWeightBy = null;
        Touch(ticket, email);
        await _db.SaveChangesAsync();
        return await GetAsync(ticket.Id);
    }

    public async Task<SupportUsageDto> GetUsageAsync(Guid affiliateId)
    {
        var affiliate = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == affiliateId)
            ?? throw new KeyNotFoundException("Negocio no encontrado.");
        var period = PeriodOf(DateTime.UtcNow);
        var (planKey, points, hours, hasAddOn) = await QuotaForAsync(affiliate);
        var used = await UsedPointsAsync(affiliateId, period);
        return new SupportUsageDto(period, planKey, hasAddOn, points, used, Math.Max(0, points - used), hours);
    }

    // ── Catálogo y topes ──

    public async Task<SupportCatalogDto> GetCatalogAsync()
    {
        var types = await _db.SupportRequestTypes.AsNoTracking().OrderBy(t => t.SortOrder).ThenBy(t => t.NameEs).ToListAsync();
        var quotas = await _db.SupportPlanQuotas.AsNoTracking().ToListAsync();
        var order = new[] { "starter", "growth", "professional", "addon" };
        return new SupportCatalogDto(
            types.Select(ToDto).ToList(),
            quotas.OrderBy(q => Array.IndexOf(order, q.Key)).Select(q => new SupportQuotaDto(q.Key, q.MonthlyPoints, q.ResponseHours)).ToList());
    }

    public async Task<SupportRequestTypeDto> UpsertTypeAsync(string? email, SupportTypeUpsertRequest request)
    {
        var key = (request.Key ?? "").Trim().ToLowerInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z0-9_]{2,40}$"))
            throw new ArgumentException("La clave usa solo minúsculas, números y _ (2 a 40).");
        var nameEs = RequireText(request.NameEs, 80, "Falta el nombre en español.");
        var nameEn = RequireText(request.NameEn, 80, "Falta el nombre en inglés.");
        if (request.Weight < 0 || request.Weight > 100) throw new ArgumentException("El peso va de 0 a 100.");

        var type = await _db.SupportRequestTypes.FirstOrDefaultAsync(t => t.Key == key);
        if (type == null)
        {
            type = new SupportRequestType { Key = key, CreatedBy = email };
            _db.SupportRequestTypes.Add(type);
        }
        type.NameEs = nameEs;
        type.NameEn = nameEn;
        type.DescEs = Clip(request.DescEs, 300);
        type.DescEn = Clip(request.DescEn, 300);
        type.IsQuote = request.IsQuote;
        type.Weight = request.IsQuote ? 0 : request.Weight;
        type.SortOrder = request.SortOrder;
        type.Active = request.Active;
        var level = (request.ImpactLevel ?? "green").Trim().ToLowerInvariant();
        if (level is not ("green" or "yellow" or "red")) throw new ArgumentException("Nivel de impacto inválido.");
        type.ImpactLevel = level;
        if (request.EstimatedTokens is < 0 or > 10_000_000) throw new ArgumentException("Tokens estimados fuera de rango.");
        type.EstimatedTokens = request.EstimatedTokens ?? 0;
        type.UpdatedAt = DateTime.UtcNow;
        type.UpdatedBy = email;
        await _db.SaveChangesAsync();
        return ToDto(type);
    }

    public async Task<IReadOnlyList<SupportQuotaDto>> UpdateQuotasAsync(string? email, SupportQuotasUpdateRequest request)
    {
        var valid = new[] { "starter", "growth", "professional", "addon" };
        foreach (var q in request.Quotas ?? Array.Empty<SupportQuotaDto>())
        {
            var key = (q.Key ?? "").Trim().ToLowerInvariant();
            if (!valid.Contains(key)) throw new ArgumentException($"Plan desconocido: {q.Key}.");
            if (q.MonthlyPoints < 0 || q.MonthlyPoints > 1000) throw new ArgumentException("Los puntos van de 0 a 1000.");
            if (q.ResponseHours < 1 || q.ResponseHours > 720) throw new ArgumentException("El tiempo de respuesta va de 1 a 720 horas.");

            var row = await _db.SupportPlanQuotas.FirstOrDefaultAsync(r => r.Key == key);
            if (row == null)
            {
                row = new SupportPlanQuota { Key = key };
                _db.SupportPlanQuotas.Add(row);
            }
            row.MonthlyPoints = q.MonthlyPoints;
            row.ResponseHours = q.ResponseHours;
            row.UpdatedAt = DateTime.UtcNow;
            row.UpdatedBy = email;
        }
        await _db.SaveChangesAsync();
        return (await GetCatalogAsync()).Quotas;
    }

    // ── Escaladas (Fase 3: cambio en ROJO intentado por soporte) ──

    public async Task EscalateAsync(Guid affiliateId, Guid? ticketId, string? actorEmail, IReadOnlyList<string> details)
    {
        var text = string.Join("; ", details);
        SupportTicket? ticket = ticketId.HasValue
            ? await _db.SupportTickets.FirstOrDefaultAsync(t => t.Id == ticketId.Value && t.AffiliateId == affiliateId)
            : null;
        var affiliateName = await _db.Affiliates.Where(a => a.Id == affiliateId).Select(a => a.Name).FirstOrDefaultAsync() ?? "negocio";

        if (ticket != null)
        {
            ticket.Escalated = true;
            ticket.EscalatedAt = DateTime.UtcNow;
            ticket.Priority = SupportPriorities.High;
            AddSystemMessage(ticket, $"ESCALADA: {actorEmail ?? "soporte"} intentó un cambio en ROJO que no se guardó: {text}. Lo aprueba o lo hace el admin.");
            Touch(ticket, actorEmail);
            await _db.SaveChangesAsync();
        }

        var owners = await _db.PlatformAdmins.AsNoTracking().Where(a => a.Role == PlatformAdminRole.Owner).Select(a => a.Id).ToArrayAsync();
        var title = ticket != null ? $"Escalada #{ticket.Number} · {affiliateName}" : $"Cambio en rojo bloqueado · {affiliateName}";
        await PushToAdminsAsync(owners, title, $"{actorEmail ?? "Soporte"}: {Short(text)}", ticket?.Id ?? Guid.Empty, "escalated");
    }

    public async Task<SupportTicketDetailDto> ClearEscalationAsync(Guid ticketId, string? email)
    {
        var ticket = await LoadAsync(ticketId);
        if (!ticket.Escalated) return await GetAsync(ticket.Id);
        ticket.Escalated = false;
        AddSystemMessage(ticket, $"Escalada atendida por {email ?? "el admin"}.");
        Touch(ticket, email);
        await _db.SaveChangesAsync();
        return await GetAsync(ticket.Id);
    }

    // ── Push de colaboradores ──

    public async Task SubscribeAdminPushAsync(string adminUserId, AdminPushSubscribeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Endpoint) || !request.Endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Suscripción inválida.");
        if (string.IsNullOrWhiteSpace(request.P256dh) || string.IsNullOrWhiteSpace(request.Auth))
            throw new ArgumentException("Suscripción inválida.");

        var admin = await _db.PlatformAdmins.FirstOrDefaultAsync(a => a.SupabaseUserId == adminUserId)
            ?? throw new UnauthorizedAccessException("No estás en el equipo de MaalCa.");
        var lang = request.Lang == "en" ? "en" : "es";

        var sub = await _db.PlatformAdminPushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == request.Endpoint);
        if (sub == null)
        {
            sub = new PlatformAdminPushSubscription { Endpoint = request.Endpoint };
            _db.PlatformAdminPushSubscriptions.Add(sub);
        }
        sub.PlatformAdminId = admin.Id;
        sub.P256dh = request.P256dh;
        sub.Auth = request.Auth;
        sub.Lang = lang;
        sub.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task UnsubscribeAdminPushAsync(string endpoint)
    {
        var sub = await _db.PlatformAdminPushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint);
        if (sub == null) return;
        _db.PlatformAdminPushSubscriptions.Remove(sub);
        await _db.SaveChangesAsync();
    }

    // ════════════════════════════ Internos ════════════════════════════

    private async Task<SupportTicket> CreateCoreAsync(Guid affiliateId, string typeKey, string subject, string description, string channel,
        string? contextModule, string? contextPath, string? requestedByUserId, string? requestedByEmail, string? actorEmail)
    {
        var affiliate = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == affiliateId)
            ?? throw new KeyNotFoundException("Negocio no encontrado.");
        var key = (typeKey ?? "").Trim().ToLowerInvariant();
        var type = await _db.SupportRequestTypes.FirstOrDefaultAsync(t => t.Key == key && t.Active)
            ?? throw new ArgumentException("Elige qué tipo de ayuda necesitas.");
        var cleanSubject = RequireText(subject, MaxSubject, "Escribe en pocas palabras qué necesitas.");
        var cleanDescription = RequireText(description, MaxBody, "Cuéntanos qué necesitas.");

        var now = DateTime.UtcNow;
        var period = PeriodOf(now);
        var (_, points, hours, _) = await QuotaForAsync(affiliate);
        var used = await UsedPointsAsync(affiliateId, period);
        var weight = type.IsQuote ? 0 : type.Weight;
        // Pasar el tope no bloquea: entra con prioridad baja y sin tiempo garantizado. Las cotizaciones y lo
        // que no cuesta puntos (errores de la plataforma) siempre tienen tiempo de respuesta.
        var overQuota = weight > 0 && used + weight > points;

        var ticket = new SupportTicket
        {
            AffiliateId = affiliateId,
            RequestTypeId = type.Id,
            RequestedByUserId = requestedByUserId,
            RequestedByEmail = requestedByEmail,
            Channel = channel,
            Subject = cleanSubject,
            Description = cleanDescription,
            ContextModule = contextModule,
            ContextPath = contextPath,
            Status = SupportStatuses.New,
            Priority = overQuota ? SupportPriorities.Low : (key == "bug" ? SupportPriorities.High : SupportPriorities.Normal),
            Weight = weight,
            IsQuote = type.IsQuote,
            OverQuota = overQuota,
            Period = period,
            DueAt = overQuota ? null : now.AddHours(hours),
            LastActivityAt = now,
            CreatedBy = actorEmail,
        };
        _db.SupportTickets.Add(ticket);
        await _db.SaveChangesAsync();

        if (overQuota)
            AddSystemMessage(ticket, $"Entró pasado el tope del mes ({used} de {points} puntos usados). Prioridad baja; ofrecer punto extra o el add-on de soporte.");
        if (type.IsQuote)
            AddSystemMessage(ticket, "Funcionalidad nueva: no consume puntos, se cotiza aparte.");
        if (overQuota || type.IsQuote) await _db.SaveChangesAsync();

        await NotifyStaffAsync(ticket, $"Nueva solicitud #{ticket.Number} · {affiliate.Name}", $"{type.NameEs}: {cleanSubject}", "new");
        return ticket;
    }

    private Task<bool> HasSupportAddOnAsync(Affiliate affiliate) =>
        affiliate.IsCorporate
            ? Task.FromResult(true)
            : _db.AffiliateAddOns.AsNoTracking().AnyAsync(x => x.AffiliateId == affiliate.Id && x.EndedAt == null
                && x.PlatformAddOn.Key == PricingEngine.KeySupport);

    private async Task<(string PlanKey, int Points, int Hours, bool HasAddOn)> QuotaForAsync(Affiliate affiliate)
    {
        var planKey = affiliate.Plan switch
        {
            Plan.Enterprise => "professional",
            Plan.Entrepreneur => "growth",
            _ => "starter",
        };
        var quotas = await _db.SupportPlanQuotas.AsNoTracking().Where(q => q.Key == planKey || q.Key == "addon").ToListAsync();
        var plan = quotas.FirstOrDefault(q => q.Key == planKey);
        var hasAddOn = await HasSupportAddOnAsync(affiliate);
        var addOn = hasAddOn ? quotas.FirstOrDefault(q => q.Key == "addon") : null;

        var points = (plan?.MonthlyPoints ?? 0) + (addOn?.MonthlyPoints ?? 0);
        var hours = addOn?.ResponseHours ?? plan?.ResponseHours ?? 72;
        return (planKey, points, hours, hasAddOn);
    }

    private Task<int> UsedPointsAsync(Guid affiliateId, string period) =>
        _db.SupportTickets.AsNoTracking()
            .Where(t => t.AffiliateId == affiliateId && t.Period == period && !t.IsQuote && t.Status != SupportStatuses.Cancelled)
            .SumAsync(t => t.Weight);

    private async Task<SupportTicketDetailDto> GetAsync(Guid ticketId, bool includeInternal)
    {
        var t = await SummaryQuery().FirstOrDefaultAsync(x => x.Id == ticketId)
            ?? throw new KeyNotFoundException("Solicitud no encontrada.");
        var messages = await _db.SupportTicketMessages.AsNoTracking()
            .Where(m => m.TicketId == ticketId && (includeInternal || !m.Internal))
            .OrderBy(m => m.CreatedAt)
            .Select(m => new SupportMessageDto(m.Id, m.AuthorKind, m.AuthorEmail, m.Body, m.Internal, m.CreatedAt))
            .ToListAsync();
        var usage = await GetUsageAsync(t.AffiliateId);

        // Gasto real de IA del negocio este mes (AgentJob), para decidir antes de pedir otro comercial.
        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var ai = await _db.Set<AgentJob>().AsNoTracking()
            .Where(j => j.AffiliateId == t.AffiliateId && j.CreatedAt >= monthStart)
            .GroupBy(_ => 1)
            .Select(g => new { Tokens = g.Sum(j => (long)j.TokensInput + j.TokensOutput), Cost = g.Sum(j => j.CostUsd) })
            .FirstOrDefaultAsync();
        var typeLevel = t.RequestType?.ImpactLevel ?? "green";
        var impact = new SupportImpactDto(typeLevel, LevelNoteEs(typeLevel), t.RequestType?.EstimatedTokens ?? 0,
            ai?.Tokens ?? 0, ai?.Cost ?? 0m, t.Escalated, t.EscalatedAt);

        return new SupportTicketDetailDto(ToSummary(t), t.Description, t.ContextModule, t.ContextPath, t.RequestedByEmail,
            includeInternal ? t.ProposedWeightBy : null, t.FirstResponseAt, t.ResolvedAt, messages, usage, impact);
    }

    private IQueryable<SupportTicket> SummaryQuery() =>
        _db.SupportTickets.AsNoTracking()
            .Include(t => t.Affiliate)
            .Include(t => t.RequestType)
            .Include(t => t.AssignedAdmin);

    private async Task<SupportTicket> LoadAsync(Guid ticketId) =>
        await _db.SupportTickets.FirstOrDefaultAsync(t => t.Id == ticketId)
            ?? throw new KeyNotFoundException("Solicitud no encontrada.");

    private void AddSystemMessage(SupportTicket ticket, string body) =>
        _db.SupportTicketMessages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id, AuthorKind = "system", Body = body, Internal = true,
        });

    private static void Touch(SupportTicket ticket, string? email)
    {
        var now = DateTime.UtcNow;
        ticket.LastActivityAt = now;
        ticket.UpdatedAt = now;
        ticket.UpdatedBy = email;
    }

    /// <summary>Al asignado si hay uno; si no, a todo el equipo.</summary>
    private async Task NotifyStaffAsync(SupportTicket ticket, string title, string body, string kind)
    {
        try
        {
            var adminIds = ticket.AssignedAdminId.HasValue
                ? new[] { ticket.AssignedAdminId.Value }
                : await _db.PlatformAdmins.AsNoTracking().Select(a => a.Id).ToArrayAsync();
            await PushToAdminsAsync(adminIds, title, body, ticket.Id, kind);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Support] Staff push failed for ticket {TicketId}", ticket.Id);
        }
    }

    /// <summary>Mismo endpoint interno de la web que usan los avisos del dueño (web-push + VAPID viven allá).</summary>
    private async Task PushToAdminsAsync(IReadOnlyCollection<Guid> adminIds, string title, string body, Guid ticketId, string kind = "assigned")
    {
        try
        {
            var baseUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL");
            var secret = Environment.GetEnvironmentVariable("INTERNAL_NOTIFICATIONS_SECRET");
            if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(secret) || adminIds.Count == 0) return;

            var subs = await _db.PlatformAdminPushSubscriptions.Where(s => adminIds.Contains(s.PlatformAdminId)).ToListAsync();
            if (subs.Count == 0) return;

            // Los textos de soporte son internos y en español; el colaborador que use el panel en inglés los ve igual.
            var payload = new
            {
                subscriptions = subs.Select(s => new { endpoint = s.Endpoint, p256dh = s.P256dh, auth = s.Auth, lang = s.Lang }),
                message = new { type = $"support-{kind}", title, body, titleEn = title, bodyEn = body, path = ticketId == Guid.Empty ? "/ops/soporte" : $"/ops/soporte/{ticketId}" },
            };

            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/notifications/push") { Content = content };
            request.Headers.Add("X-Internal-Secret", secret);

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("[Support] Push failed ({Status})", response.StatusCode);
                return;
            }

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("expired", out var expiredEl) && expiredEl.ValueKind == JsonValueKind.Array)
            {
                var expired = expiredEl.EnumerateArray().Select(e => e.GetString()).Where(e => !string.IsNullOrEmpty(e)).ToList();
                if (expired.Count > 0)
                {
                    _db.PlatformAdminPushSubscriptions.RemoveRange(subs.Where(s => expired.Contains(s.Endpoint)));
                    await _db.SaveChangesAsync();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Support] Push threw");
        }
    }

    private static SupportRequestTypeDto ToDto(SupportRequestType t) =>
        new(t.Id, t.Key, t.NameEs, t.NameEn, t.DescEs, t.DescEn, t.Weight, t.IsQuote, t.SortOrder, t.Active, t.ImpactLevel, t.EstimatedTokens);

    private static string LevelNoteEs(string level) => level switch
    {
        "red" => "Rojo: lo aprueba o lo hace el admin. Si soporte intenta guardarlo, se bloquea y se escala solo.",
        "yellow" => "Amarillo: confirma con el cliente antes de dar por resuelta la solicitud.",
        _ => "Verde: lo resuelve soporte.",
    };

    private static SupportTicketSummaryDto ToSummary(SupportTicket t) => new(
        t.Id, t.Number, t.AffiliateId, t.Affiliate?.Name ?? "", t.Affiliate?.Slug,
        t.RequestType?.Key ?? "", t.RequestType?.NameEs ?? "", t.RequestType?.NameEn ?? "",
        t.Subject, t.Status, t.Priority, t.Weight, t.IsQuote, t.OverQuota, t.Channel,
        t.AssignedAdminId, t.AssignedAdmin?.Email, t.ProposedWeight, t.DueAt, t.CreatedAt, t.LastActivityAt,
        t.RequestType?.ImpactLevel ?? "green", t.Escalated);

    private static string PeriodOf(DateTime utc) => utc.ToString("yyyy-MM");

    private static string RequireText(string? value, int max, string message)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) throw new ArgumentException(message);
        return v.Length > max ? v[..max] : v;
    }

    private static string? Clip(string? value, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        return v.Length > max ? v[..max] : v;
    }

    private static string Short(string text) => text.Length > 140 ? text[..140] + "…" : text;

    private static string StatusLabelEs(string status) => status switch
    {
        SupportStatuses.New => "nueva",
        SupportStatuses.InProgress => "en curso",
        SupportStatuses.WaitingCustomer => "esperando al cliente",
        SupportStatuses.Resolved => "resuelta",
        SupportStatuses.Cancelled => "cancelada",
        _ => status,
    };
}
