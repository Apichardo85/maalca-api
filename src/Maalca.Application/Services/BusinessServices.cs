using Maalca.Application.Inventory;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

// Nota: este archivo deliberadamente NO tiene `using Stripe;`/`using Stripe.Checkout;` a nivel de
// archivo — Stripe.Invoice/Stripe.Product/Stripe.InvoiceItem colisionan (CS0104, ambiguous
// reference) con las entidades de dominio del mismo nombre que ya viven en TODO este archivo
// (ProductService, InvoiceService y compañía). Los tipos de Stripe usados en
// InvoiceService.CreateInvoiceCheckoutAsync están totalmente calificados (Stripe.XxxOptions) en
// vez de importados, a propósito.

public class AppointmentService : IAppointmentService
{
    private readonly AppDbContext _context;
    private readonly ICustomerService _customerService;
    private readonly IAppointmentNotificationService _notifications;

    public AppointmentService(AppDbContext context, ICustomerService customerService, IAppointmentNotificationService notifications)
    {
        _context = context;
        _customerService = customerService;
        _notifications = notifications;
    }

    // Confirmar/cancelar desde el panel le avisa al cliente por correo (si tiene). Best-effort.
    private async Task NotifyStatusChangeAsync(Guid appointmentId, string previousStatus)
    {
        var appt = await _context.Appointments.AsNoTracking()
            .Include(a => a.Customer).Include(a => a.Service).Include(a => a.AssignedTo).Include(a => a.Affiliate)
            .FirstOrDefaultAsync(a => a.Id == appointmentId);
        if (appt == null || appt.Status == previousStatus || appt.Customer == null || appt.Affiliate == null) return;
        var kind = appt.Status switch { "Confirmed" => "confirmed", "Cancelled" => "cancelled", _ => null };
        if (kind == null || string.IsNullOrWhiteSpace(appt.Customer.Email)) return;
        await _notifications.NotifyAppointmentStatusAsync(
            appt, appt.Customer, appt.Affiliate.Name, appt.Affiliate.Slug ?? "", appt.Service?.Name ?? "",
            appt.AssignedTo?.Name, kind, appt.IsVirtual ? appt.Affiliate.ZoomLink : null,
            appt.Service?.DurationMinutes, appt.Affiliate.Timezone);
    }

    public async Task<PaginatedResponse<Appointment>> GetAppointmentsAsync(Guid affiliateId, DateTime? date = null, string? status = null, int page = 1)
    {
        var baseQuery = _context.Appointments.Where(a => a.AffiliateId == affiliateId);

        // AsNoTracking: sin esto, el change tracker hace "fix-up" automático de la navegación
        // inversa Service.Appointments con el mismo Appointment que se está devolviendo, creando
        // un ciclo (Appointment→Service→Appointments→mismo Appointment→...) que rompía la
        // serialización JSON a mitad de respuesta. Estos son endpoints de solo lectura — no hay
        // razón para trackear cambios.
        IQueryable<Appointment> query = baseQuery.AsNoTracking()
            .Include(a => a.Customer).Include(a => a.Service).Include(a => a.AssignedTo);

        if (date.HasValue)
            query = query.Where(a => a.Date.Date == date.Value.Date);
        if (!string.IsNullOrEmpty(status))
            query = query.Where(a => a.Status == status);

        var total = await query.CountAsync();
        var data = await query.OrderBy(a => a.Date).ThenBy(a => a.Time)
            .Skip((page - 1) * 20).Take(20).ToListAsync();

        return new PaginatedResponse<Appointment> { Data = data, Total = total, Page = page, TotalPages = (int)Math.Ceiling((double)total / 20) };
    }

    public async Task<Appointment?> GetAppointmentAsync(Guid affiliateId, Guid id)
        => await _context.Appointments.AsNoTracking()
            .Include(a => a.Customer).Include(a => a.Service).Include(a => a.AssignedTo)
            .FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);

    public async Task<Appointment> CreateAppointmentAsync(Guid affiliateId, Appointment appointment)
    {
        appointment.AffiliateId = affiliateId;
        appointment.Id = Guid.NewGuid();
        appointment.CreatedAt = DateTime.UtcNow;
        // El body llega como fecha "bare" (yyyy-MM-dd), System.Text.Json la deserializa con
        // Kind=Unspecified. La columna es timestamp with time zone y Npgsql 8+ rechaza escribir
        // ahí un DateTime Unspecified. Es una fecha de calendario, no un instante real — forzamos
        // Kind=Utc en vez de tocar el tipo de columna.
        appointment.Date = DateTime.SpecifyKind(appointment.Date.Date, DateTimeKind.Utc);

        // Mismo chequeo de choque que la reserva pública (ver doc de PublicBookingService) — el
        // dashboard nunca lo tuvo y permitía doble-agendar al mismo barbero a la misma hora. Sin
        // profesional asignado el criterio también es el mismo: con personal activo el negocio
        // asigna después y no hay conflicto; sin personal la agenda es de una sola persona.
        // La duración sale del servicio de la cita, no del body: el dashboard manda ServiceId.
        var durationMinutes = await _context.Services
            .Where(sv => sv.Id == appointment.ServiceId)
            .Select(sv => sv.DurationMinutes)
            .FirstOrDefaultAsync();

        bool conflict;
        if (appointment.AssignedToId is Guid assignedToId)
        {
            conflict = await Maalca.Application.Common.AppointmentOverlapQuery.HasOverlapAsync(
                _context.Appointments, affiliateId, assignedToId, appointment.Date.Date, appointment.Time, durationMinutes);
        }
        else
        {
            var hasActiveStaff = await _context.TeamMembers
                .AnyAsync(t => t.AffiliateId == affiliateId && t.IsActive);
            conflict = !hasActiveStaff && await Maalca.Application.Common.AppointmentOverlapQuery.HasOverlapAsync(
                _context.Appointments, affiliateId, null, appointment.Date.Date, appointment.Time, durationMinutes);
        }
        if (conflict)
            throw new InvalidOperationException("Ese horario ya no está disponible — elige otro.");

        _context.Appointments.Add(appointment);
        await _context.SaveChangesAsync();
        return appointment;
    }

    public async Task<Appointment?> UpdateAppointmentAsync(Guid affiliateId, Guid id, Appointment appointment)
    {
        var existing = await _context.Appointments.FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);
        if (existing == null) return null;

        var newDate = DateTime.SpecifyKind(appointment.Date.Date, DateTimeKind.Utc);

        // Mismo chequeo, excluyendo la propia cita que se está editando — para no bloquear
        // guardar una cita contra sí misma cuando no cambió nada relevante.
        if (appointment.AssignedToId is Guid assignedToId)
        {
            var conflict = await _context.Appointments.AnyAsync(a =>
                a.Id != id &&
                a.AffiliateId == affiliateId &&
                a.AssignedToId == assignedToId &&
                a.Date.Date == newDate.Date &&
                a.Time == appointment.Time &&
                a.Status != "Cancelled");
            if (conflict)
                throw new InvalidOperationException("Ese horario ya no está disponible — elige otro.");
        }

        var previousStatus = existing.Status;
        existing.CustomerId = appointment.CustomerId;
        existing.ServiceId = appointment.ServiceId;
        existing.Date = newDate;
        existing.Time = appointment.Time;
        existing.Status = appointment.Status;
        existing.Notes = appointment.Notes;
        existing.AssignedToId = appointment.AssignedToId;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        // Tarea #245 — solo al transicionar A Completed (no en cada guardado de una cita que ya
        // estaba Completed), para no inflar TotalVisits con cada edición menor.
        if (previousStatus != "Completed" && existing.Status == "Completed")
            await _customerService.MarkVisitCompletedAsync(existing.CustomerId);

        await NotifyStatusChangeAsync(existing.Id, previousStatus);
        return existing;
    }

    public async Task<Appointment?> UpdateAppointmentStatusAsync(Guid affiliateId, Guid id, string status)
    {
        var appointment = await _context.Appointments.FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);
        if (appointment == null) return null;
        var previousStatus = appointment.Status;
        appointment.Status = status;
        appointment.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        if (previousStatus != "Completed" && appointment.Status == "Completed")
            await _customerService.MarkVisitCompletedAsync(appointment.CustomerId);

        await NotifyStatusChangeAsync(appointment.Id, previousStatus);
        return appointment;
    }

    public async Task<bool> DeleteAppointmentAsync(Guid affiliateId, Guid id)
    {
        var appointment = await _context.Appointments.FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);
        if (appointment == null) return false;
        _context.Appointments.Remove(appointment);
        await _context.SaveChangesAsync();
        return true;
    }
}

/// <summary>Task #192 — bloqueo manual de horario, ver TimeBlock.cs.</summary>
public class TimeBlockService : ITimeBlockService
{
    private readonly AppDbContext _context;

    public TimeBlockService(AppDbContext context) => _context = context;

    public async Task<List<TimeBlock>> GetTimeBlocksAsync(Guid affiliateId, DateTime? from = null, DateTime? to = null)
    {
        IQueryable<TimeBlock> query = _context.TimeBlocks.AsNoTracking()
            .Where(b => b.AffiliateId == affiliateId);

        if (from.HasValue)
            query = query.Where(b => b.Date.Date >= from.Value.Date);
        if (to.HasValue)
            query = query.Where(b => b.Date.Date <= to.Value.Date);

        return await query.OrderBy(b => b.Date).ThenBy(b => b.StartTime).ToListAsync();
    }

    public async Task<TimeBlock> CreateTimeBlockAsync(Guid affiliateId, TimeBlock block)
    {
        block.AffiliateId = affiliateId;
        block.Id = Guid.NewGuid();
        block.CreatedAt = DateTime.UtcNow;
        // Misma razón de siempre: fecha "bare" del front deserializa Kind=Unspecified, la
        // columna es timestamptz.
        block.Date = DateTime.SpecifyKind(block.Date.Date, DateTimeKind.Utc);

        _context.TimeBlocks.Add(block);
        await _context.SaveChangesAsync();
        return block;
    }

    public async Task<bool> DeleteTimeBlockAsync(Guid affiliateId, Guid id)
    {
        var block = await _context.TimeBlocks.FirstOrDefaultAsync(b => b.Id == id && b.AffiliateId == affiliateId);
        if (block is null) return false;
        _context.TimeBlocks.Remove(block);
        await _context.SaveChangesAsync();
        return true;
    }
}

/// <summary>Task #194 — propuestas de servicio con aceptación pública, ver Proposal.cs.</summary>
public class ProposalService : IProposalService
{
    private readonly AppDbContext _context;
    private readonly ICustomerService _customerService;
    private readonly IProposalNotificationService _notifications;

    public ProposalService(AppDbContext context, ICustomerService customerService, IProposalNotificationService notifications)
    {
        _context = context;
        _customerService = customerService;
        _notifications = notifications;
    }

    public async Task<List<Proposal>> GetProposalsAsync(Guid affiliateId)
        => await _context.Proposals.AsNoTracking()
            .Include(p => p.Items.OrderBy(i => i.SortOrder))
            .Where(p => p.AffiliateId == affiliateId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();

    public async Task<Proposal?> GetProposalAsync(Guid affiliateId, Guid id)
        => await _context.Proposals.AsNoTracking()
            .Include(p => p.Items.OrderBy(i => i.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);

    public async Task<Proposal> CreateProposalAsync(Guid affiliateId, Proposal proposal)
    {
        var lines = proposal.Items?.ToList() ?? new List<ProposalItem>();
        proposal.Items = new List<ProposalItem>();
        proposal.AffiliateId = affiliateId;
        proposal.Id = Guid.NewGuid();
        proposal.Token = Guid.NewGuid();
        proposal.Status = "Draft";
        proposal.CreatedAt = DateTime.UtcNow;
        // Lo que no se confía del navegador: el origen y la cuenta de tienda los pone el servidor.
        proposal.Source = "manual";
        proposal.StoreCustomerId = null;
        proposal.Customer = null;
        proposal.StoreCustomer = null;
        proposal.Affiliate = null;
        // Bug real: truncar a medianoche del dia elegido dejaba la propuesta expirada casi de
        // inmediato (si "hoy" ya paso la medianoche UTC, ExpiresAt < UtcNow desde el momento de
        // crearla). Fin del dia elegido, no el inicio.
        if (proposal.ExpiresAt.HasValue)
            proposal.ExpiresAt = DateTime.SpecifyKind(proposal.ExpiresAt.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

        // Cliente elegido en el dashboard = llave directa (validada contra este negocio). Sin cliente elegido se
        // mantiene lo de siempre (tarea #244): si el negocio dejó un teléfono, vincula o crea el Customer.
        proposal.CustomerId = await OwnedCustomerIdAsync(affiliateId, proposal.CustomerId);
        if (proposal.CustomerId is null)
        {
            var customer = await _customerService.ResolveOrCreateCustomerAsync(affiliateId, proposal.CustomerName, proposal.CustomerPhone);
            proposal.CustomerId = customer?.Id;
        }

        // Documento comercial: contacto, condiciones e impuesto limpios; lo que no venga lo hereda del negocio
        // (vigencia y condiciones por defecto, nombre del impuesto).
        proposal.ContactName = ProposalDefaults.CleanText(proposal.ContactName, 200);
        proposal.Terms = ProposalDefaults.CleanText(proposal.Terms, ProposalDefaults.MaxTermsLength);
        proposal.TaxLabel = ProposalDefaults.CleanText(proposal.TaxLabel, 40);
        var affiliate = await _context.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == affiliateId);
        if (affiliate is not null)
            ProposalDefaults.Apply(proposal, affiliate, await BusinessTax.ForDocumentsAsync(_context, affiliate));

        ProposalLines.Replace(proposal, lines, await OwnedItemIdsAsync(affiliateId, lines));

        _context.Proposals.Add(proposal);
        await _context.SaveChangesAsync();
        return proposal;
    }

    public async Task<Proposal?> UpdateProposalAsync(Guid affiliateId, Guid id, Proposal input)
    {
        var proposal = await _context.Proposals
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (proposal is null) return null;
        if (proposal.Status != "Draft")
            throw new InvalidOperationException("Solo se edita una cotización en borrador. Duplícala o crea otra.");
        if (string.IsNullOrWhiteSpace(input.CustomerName) || string.IsNullOrWhiteSpace(input.Title))
            throw new ArgumentException("Cliente y título son requeridos.");

        proposal.CustomerName = input.CustomerName.Trim();
        proposal.CustomerEmail = input.CustomerEmail?.Trim();
        proposal.CustomerPhone = input.CustomerPhone?.Trim();
        proposal.Title = input.Title.Trim();
        proposal.Description = input.Description;
        proposal.Currency = string.IsNullOrWhiteSpace(input.Currency) ? proposal.Currency : input.Currency.Trim().ToUpperInvariant();
        proposal.AttachmentUrl = input.AttachmentUrl;
        proposal.AttachmentName = input.AttachmentName;
        proposal.ExpiresAt = input.ExpiresAt.HasValue
            ? DateTime.SpecifyKind(input.ExpiresAt.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc)
            : null;
        proposal.CustomerId = await OwnedCustomerIdAsync(affiliateId, input.CustomerId) ?? proposal.CustomerId;
        // null = no lo tocó (un cliente que aún no manda el campo); "" = lo borró.
        // Las notas llevan el RNC y el mensaje que el cliente escribió al pedir la cotización; el editor no las manda.
        if (input.Notes is not null) proposal.Notes = ProposalDefaults.CleanText(input.Notes, 4000);
        if (input.ContactName is not null) proposal.ContactName = ProposalDefaults.CleanText(input.ContactName, 200);
        if (input.Terms is not null) proposal.Terms = ProposalDefaults.CleanText(input.Terms, ProposalDefaults.MaxTermsLength);
        if (input.TaxLabel is not null) proposal.TaxLabel = ProposalDefaults.CleanText(input.TaxLabel, 40);

        var lines = input.Items?.ToList() ?? new List<ProposalItem>();
        _context.ProposalItems.RemoveRange(proposal.Items);
        if (lines.Count == 0) proposal.Amount = input.Amount;
        ProposalLines.Replace(proposal, lines, await OwnedItemIdsAsync(affiliateId, lines));
        foreach (var item in proposal.Items) _context.ProposalItems.Add(item);
        proposal.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return proposal;
    }

    public async Task<Order?> ConvertToOrderAsync(Guid affiliateId, Guid id)
    {
        var proposal = await _context.Proposals
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (proposal is null) return null;
        if (proposal.Status != "Accepted")
            throw new InvalidOperationException("Solo una cotización aceptada se convierte en pedido.");
        return await ConvertAcceptedAsync(proposal);
    }

    /// <summary>
    /// Cotización aceptada → pedido Pendiente (canal "Quote") con las líneas tal cual se cotizaron. Idempotente por el
    /// índice único Orders.ProposalId. El pedido no descuenta inventario hasta que el dueño lo marca pagado (mismo
    /// camino de siempre); la factura e-CF sale desde el pedido como cualquier otro.
    /// </summary>
    private async Task<Order?> ConvertAcceptedAsync(Proposal proposal)
    {
        var existing = await _context.Orders.FirstOrDefaultAsync(o => o.ProposalId == proposal.Id && o.AffiliateId == proposal.AffiliateId);
        if (existing is not null) return existing;
        if (proposal.Items.Count == 0)
            throw new InvalidOperationException("Esta cotización no tiene líneas: no hay qué pasar a pedido.");

        var items = proposal.Items.OrderBy(i => i.SortOrder).Select(i =>
        {
            var whole = i.Quantity == Math.Floor(i.Quantity) && i.Quantity <= int.MaxValue;
            // Cantidad fraccionaria (solo líneas libres): una línea por el total, con la cantidad en el nombre.
            return whole
                ? new OrderItemDto(i.InventoryItemId?.ToString() ?? $"quote-line-{i.Id}", i.Description,
                    (int)i.Quantity == 0 ? i.LineTotal : Math.Round(i.LineTotal / i.Quantity, 2), (int)i.Quantity)
                : new OrderItemDto($"quote-line-{i.Id}", $"{i.Description} ({i.Quantity:0.###})", i.LineTotal, 1);
        }).ToList();

        var subtotal = proposal.Subtotal ?? proposal.Items.Sum(i => i.LineTotal);
        var tax = proposal.Tax ?? 0m;
        // Una sola tasa en todas las líneas = la tasa del pedido (la factura e-CF la usa para el ITBIS).
        var rates = proposal.Items.Select(i => i.TaxRate).Distinct().ToList();
        decimal? taxRate = rates.Count == 1 && rates[0] > 0 ? rates[0] : null;
        var order = new Order
        {
            AffiliateId = proposal.AffiliateId,
            CustomerName = proposal.CustomerName,
            CustomerPhone = proposal.CustomerPhone,
            CustomerEmail = proposal.CustomerEmail,
            Notes = $"Cotización: {proposal.Title}",
            ItemsJson = JsonArrayField.Serialize(items),
            Subtotal = subtotal,
            Tax = tax,
            TaxRate = taxRate,
            Tip = 0,
            Total = subtotal + tax,
            Currency = string.IsNullOrWhiteSpace(proposal.Currency) ? "USD" : proposal.Currency.ToUpperInvariant(),
            Status = OrderStatus.Pending,
            CustomerId = proposal.CustomerId,
            StoreCustomerId = proposal.StoreCustomerId,
            ProposalId = proposal.Id,
            Channel = "Quote",
            TrackingToken = OrderService.NewTrackingToken(),
        };
        _context.Orders.Add(order);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Carrera (dos clics): el índice único ya tiene el pedido de esta cotización.
            _context.Entry(order).State = EntityState.Detached;
            return await _context.Orders.FirstOrDefaultAsync(o => o.ProposalId == proposal.Id);
        }
        return order;
    }

    private async Task<Guid?> OwnedCustomerIdAsync(Guid affiliateId, Guid? customerId)
    {
        if (customerId is not { } cid) return null;
        return await _context.Customers.AnyAsync(c => c.Id == cid && c.AffiliateId == affiliateId) ? cid : null;
    }

    private async Task<HashSet<Guid>> OwnedItemIdsAsync(Guid affiliateId, IEnumerable<ProposalItem> lines)
    {
        var ids = lines.Where(l => l.InventoryItemId.HasValue).Select(l => l.InventoryItemId!.Value).Distinct().ToList();
        if (ids.Count == 0) return new HashSet<Guid>();
        return (await _context.InventoryItems
            .Where(i => i.AffiliateId == affiliateId && ids.Contains(i.Id))
            .Select(i => i.Id).ToListAsync()).ToHashSet();
    }

    // "Enviar" marca el estado para que el cliente pueda aceptarla (antes de esto,
    // AcceptPublicProposalAsync la rechaza por seguir en Draft) y, si el cliente tiene correo,
    // dispara un email real con el link — antes solo quedaba en manos del dueño copiarlo y
    // mandarlo por su cuenta. Si no hay correo, el link se sigue pudiendo copiar/mandar por
    // WhatsApp igual que antes.
    public async Task<Proposal?> SendProposalAsync(Guid affiliateId, Guid id)
    {
        var proposal = await _context.Proposals
            .Include(p => p.Affiliate)
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (proposal is null) return null;
        // Una solicitud de la tienda nace con el precio del catálogo, que en "precio bajo consulta" es 0: enviarla sin
        // completar sería una oferta gratis que el cliente puede aceptar. Para regalar una línea: precio y 100 % de descuento.
        if (proposal.Source == "store_request")
        {
            var missing = proposal.Items.Where(i => i.UnitPrice <= 0).OrderBy(i => i.SortOrder).Select(i => i.Description).ToList();
            if (missing.Count > 0)
            {
                var names = string.Join(", ", missing.Take(3)) + (missing.Count > 3 ? $" (+{missing.Count - 3})" : "");
                throw new InvalidOperationException($"Falta el precio de: {names}. Edítala antes de enviar. / Missing price for: {names}. Edit it before sending.");
            }
        }
        // La vigencia por defecto se fijó al crear la solicitud; si el dueño responde después, saldría ya vencida y el
        // cliente no podría aceptarla. Se cuenta de nuevo desde el envío; sin vigencia por defecto, el dueño elige la fecha.
        if (proposal.ExpiresAt is { } expires && expires < DateTime.UtcNow)
        {
            if (proposal.Affiliate?.ProposalDefaultValidityDays is not (int and > 0))
                throw new InvalidOperationException("La fecha de vencimiento ya pasó. Edítala antes de enviar. / The expiration date has passed. Edit it before sending.");
            proposal.ExpiresAt = ProposalDefaults.ValidUntil(proposal.Affiliate.ProposalDefaultValidityDays.Value);
        }
        proposal.Status = "Sent";
        proposal.SentAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var webUrl = Environment.GetEnvironmentVariable("MAALCA_WEB_URL")?.TrimEnd('/') ?? "https://maalca.com";
        var proposalLink = $"{webUrl}/propuesta/{proposal.Token}";
        await _notifications.NotifyProposalSentAsync(proposal, proposal.Affiliate?.Name ?? "", proposalLink);

        return proposal;
    }

    public async Task<bool> DeleteProposalAsync(Guid affiliateId, Guid id)
    {
        var proposal = await _context.Proposals.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (proposal is null) return false;
        _context.Proposals.Remove(proposal);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<Proposal?> GetPublicProposalAsync(Guid token)
        => await _context.Proposals.AsNoTracking()
            .Include(p => p.Affiliate)
            .Include(p => p.Customer)
            .Include(p => p.Items.OrderBy(i => i.SortOrder))
            .FirstOrDefaultAsync(p => p.Token == token);

    public async Task<Proposal> AcceptPublicProposalAsync(Guid token, string signedByName, string? ip, string? userAgent)
    {
        var proposal = await _context.Proposals
            .Include(p => p.Affiliate)
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Token == token);
        if (proposal is null)
            throw new KeyNotFoundException();
        if (proposal.Status != "Sent")
            throw new InvalidOperationException("Esta propuesta ya no está disponible para aceptar.");
        if (proposal.ExpiresAt.HasValue && proposal.ExpiresAt.Value < DateTime.UtcNow)
        {
            proposal.Status = "Expired";
            await _context.SaveChangesAsync();
            throw new InvalidOperationException("Esta propuesta expiró.");
        }
        if (string.IsNullOrWhiteSpace(signedByName))
            throw new ArgumentException("El nombre es requerido para aceptar.");

        proposal.Status = "Accepted";
        proposal.AcceptedAt = DateTime.UtcNow;
        proposal.AcceptedByName = signedByName.Trim();
        proposal.AcceptedIp = ip;
        proposal.AcceptedUserAgent = userAgent;
        await _context.SaveChangesAsync();

        if (proposal.Affiliate is not null)
            await _notifications.NotifyProposalAcceptedAsync(proposal, proposal.Affiliate);

        // Tienda en modo cotización: la cotización aceptada con productos del catálogo pasa sola a pedido pendiente.
        // En cualquier otro negocio el dueño decide con "Pasar a pedido". Si falla, la aceptación ya quedó guardada.
        if (proposal.Items.Any(i => i.InventoryItemId.HasValue)
            && (proposal.Source == "store_request" || StoreSaleModes.AllowsQuote(proposal.Affiliate?.StoreSaleMode)))
        {
            try { await ConvertAcceptedAsync(proposal); }
            catch (Exception) { /* el dueño puede reintentar desde el dashboard */ }
        }

        return proposal;
    }
}

public class TableReservationService : ITableReservationService
{
    private readonly AppDbContext _context;
    private readonly ICustomerService _customerService;
    private readonly IReservationNotificationService _notifications;

    public TableReservationService(AppDbContext context, ICustomerService customerService, IReservationNotificationService notifications)
    {
        _context = context;
        _customerService = customerService;
        _notifications = notifications;
    }

    // Confirmar o cancelar una reserva le avisa al comensal por correo (si dejó uno). Best-effort:
    // el servicio de notificación no lanza y esto solo corre cuando el estado realmente cambió.
    private async Task NotifyStatusChangeAsync(TableReservation reservation, string previousStatus)
    {
        if (previousStatus == reservation.Status || string.IsNullOrWhiteSpace(reservation.CustomerEmail)) return;
        var kind = reservation.Status switch { "Confirmed" => "confirmed", "Cancelled" => "cancelled", _ => null };
        if (kind == null) return;
        var affiliate = await _context.Affiliates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == reservation.AffiliateId);
        if (affiliate == null) return;
        await _notifications.NotifyReservationStatusAsync(reservation, affiliate, kind);
    }

    public async Task<PaginatedResponse<TableReservation>> GetReservationsAsync(Guid affiliateId, DateTime? date = null, string? status = null, int page = 1)
    {
        IQueryable<TableReservation> query = _context.TableReservations.AsNoTracking()
            .Where(r => r.AffiliateId == affiliateId);

        if (date.HasValue)
            query = query.Where(r => r.Date.Date == date.Value.Date);
        if (!string.IsNullOrEmpty(status))
            query = query.Where(r => r.Status == status);

        var total = await query.CountAsync();
        var data = await query.OrderBy(r => r.Date).ThenBy(r => r.Time)
            .Skip((page - 1) * 20).Take(20).ToListAsync();

        return new PaginatedResponse<TableReservation> { Data = data, Total = total, Page = page, TotalPages = (int)Math.Ceiling((double)total / 20) };
    }

    public async Task<TableReservation?> GetReservationAsync(Guid affiliateId, Guid id)
        => await _context.TableReservations.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id && r.AffiliateId == affiliateId);

    public async Task<TableReservation> CreateReservationAsync(Guid affiliateId, TableReservation reservation)
    {
        reservation.AffiliateId = affiliateId;
        reservation.Id = Guid.NewGuid();
        reservation.CreatedAt = DateTime.UtcNow;
        // Misma razón que Appointment.Date — fecha "bare" deserializa Kind=Unspecified, la columna
        // es timestamptz y Npgsql 8+ rechaza escribir ahí un DateTime Unspecified.
        reservation.Date = DateTime.SpecifyKind(reservation.Date.Date, DateTimeKind.Utc);
        if (reservation.PartySize < 1) reservation.PartySize = 1;

        // Tarea #244 — cubre la reserva creada por el staff desde el dashboard; el flujo público
        // (PublicBookingService) ya resuelve el suyo antes de llegar acá.
        if (reservation.CustomerId is null)
        {
            var customer = await _customerService.ResolveOrCreateCustomerAsync(affiliateId, reservation.CustomerName, reservation.CustomerPhone);
            reservation.CustomerId = customer?.Id;
        }

        _context.TableReservations.Add(reservation);
        await _context.SaveChangesAsync();
        return reservation;
    }

    public async Task<TableReservation?> UpdateReservationAsync(Guid affiliateId, Guid id, TableReservation reservation)
    {
        var existing = await _context.TableReservations.FirstOrDefaultAsync(r => r.Id == id && r.AffiliateId == affiliateId);
        if (existing == null) return null;

        var previousStatus = existing.Status;
        existing.CustomerName = reservation.CustomerName;
        existing.CustomerPhone = reservation.CustomerPhone;
        existing.CustomerEmail = reservation.CustomerEmail;
        existing.Date = DateTime.SpecifyKind(reservation.Date.Date, DateTimeKind.Utc);
        existing.Time = reservation.Time;
        existing.PartySize = reservation.PartySize < 1 ? 1 : reservation.PartySize;
        existing.Status = reservation.Status;
        existing.Notes = reservation.Notes;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        if (previousStatus != "Completed" && existing.Status == "Completed" && existing.CustomerId.HasValue)
            await _customerService.MarkVisitCompletedAsync(existing.CustomerId.Value);

        await NotifyStatusChangeAsync(existing, previousStatus);
        return existing;
    }

    public async Task<TableReservation?> UpdateReservationStatusAsync(Guid affiliateId, Guid id, string status)
    {
        var reservation = await _context.TableReservations.FirstOrDefaultAsync(r => r.Id == id && r.AffiliateId == affiliateId);
        if (reservation == null) return null;
        var previousStatus = reservation.Status;
        reservation.Status = status;
        reservation.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        if (previousStatus != "Completed" && reservation.Status == "Completed" && reservation.CustomerId.HasValue)
            await _customerService.MarkVisitCompletedAsync(reservation.CustomerId.Value);

        await NotifyStatusChangeAsync(reservation, previousStatus);
        return reservation;
    }

    public async Task<bool> DeleteReservationAsync(Guid affiliateId, Guid id)
    {
        var reservation = await _context.TableReservations.FirstOrDefaultAsync(r => r.Id == id && r.AffiliateId == affiliateId);
        if (reservation == null) return false;
        _context.TableReservations.Remove(reservation);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class ServiceService : IServiceService
{
    private readonly AppDbContext _context;

    public ServiceService(AppDbContext context) => _context = context;

    public async Task<List<Maalca.Domain.Entities.Service>> GetServicesAsync(Guid affiliateId, string? category = null, string? status = null)
    {
        var query = _context.Services.Where(s => s.AffiliateId == affiliateId);
        if (!string.IsNullOrEmpty(category)) query = query.Where(s => s.Category == category);
        if (!string.IsNullOrEmpty(status)) query = query.Where(s => s.Status == status);
        return await query.ToListAsync();
    }

    public async Task<Maalca.Domain.Entities.Service?> GetServiceAsync(Guid affiliateId, Guid id)
        => await _context.Services.FirstOrDefaultAsync(s => s.Id == id && s.AffiliateId == affiliateId);

    public async Task<Maalca.Domain.Entities.Service> CreateServiceAsync(Guid affiliateId, Maalca.Domain.Entities.Service service)
    {
        service.AffiliateId = affiliateId;
        service.Id = Guid.NewGuid();
        service.CreatedAt = DateTime.UtcNow;
        _context.Services.Add(service);
        await _context.SaveChangesAsync();
        return service;
    }

    public async Task<Maalca.Domain.Entities.Service?> UpdateServiceAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.Service service)
    {
        var existing = await _context.Services.FirstOrDefaultAsync(s => s.Id == id && s.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Name = service.Name;
        existing.Description = service.Description;
        existing.Price = service.Price;
        existing.DurationMinutes = service.DurationMinutes;
        existing.Category = service.Category;
        existing.IsActive = service.IsActive;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteServiceAsync(Guid affiliateId, Guid id)
    {
        var service = await _context.Services.FirstOrDefaultAsync(s => s.Id == id && s.AffiliateId == affiliateId);
        if (service == null) return false;
        _context.Services.Remove(service);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class ActivityService : IActivityService
{
    private readonly AppDbContext _context;

    public ActivityService(AppDbContext context) => _context = context;

    public async Task<List<Maalca.Domain.Entities.Activity>> GetActivitiesAsync(Guid affiliateId, bool upcomingOnly = false)
    {
        var query = _context.Activities.Where(a => a.AffiliateId == affiliateId);
        if (upcomingOnly)
        {
            // Vence por EndsAt cuando existe (evento sigue visible mientras dura, no solo hasta
            // que arranca) -- si no tiene EndsAt, cae a StartsAt como antes.
            var now = DateTime.UtcNow;
            query = query.Where(a => a.IsActive && (a.EndsAt ?? a.StartsAt) >= now);
        }
        return await query.OrderBy(a => a.StartsAt).ToListAsync();
    }

    public async Task<Maalca.Domain.Entities.Activity?> GetActivityAsync(Guid affiliateId, Guid id)
        => await _context.Activities.FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);

    public async Task<Maalca.Domain.Entities.Activity> CreateActivityAsync(Guid affiliateId, Maalca.Domain.Entities.Activity activity)
    {
        activity.AffiliateId = affiliateId;
        activity.Id = Guid.NewGuid();
        activity.CreatedAt = DateTime.UtcNow;
        _context.Activities.Add(activity);
        await _context.SaveChangesAsync();
        return activity;
    }

    public async Task<Maalca.Domain.Entities.Activity?> UpdateActivityAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.Activity activity)
    {
        var existing = await _context.Activities.FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Title = activity.Title;
        existing.TitleEn = activity.TitleEn;
        existing.Description = activity.Description;
        existing.DescriptionEn = activity.DescriptionEn;
        existing.Location = activity.Location;
        existing.StartsAt = activity.StartsAt;
        existing.EndsAt = activity.EndsAt;
        existing.IsActive = activity.IsActive;
        existing.Capacity = activity.Capacity;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteActivityAsync(Guid affiliateId, Guid id)
    {
        var activity = await _context.Activities.FirstOrDefaultAsync(a => a.Id == id && a.AffiliateId == affiliateId);
        if (activity == null) return false;
        _context.Activities.Remove(activity);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class CommunityProgramService : ICommunityProgramService
{
    private readonly AppDbContext _context;

    public CommunityProgramService(AppDbContext context) => _context = context;

    public async Task<List<Maalca.Domain.Entities.CommunityProgram>> GetProgramsAsync(Guid affiliateId, bool activeOnly = false)
    {
        var query = _context.CommunityPrograms.Where(p => p.AffiliateId == affiliateId);
        if (activeOnly)
            query = query.Where(p => p.IsActive);
        return await query.OrderBy(p => p.SortOrder).ThenBy(p => p.Title).ToListAsync();
    }

    public async Task<Maalca.Domain.Entities.CommunityProgram?> GetProgramAsync(Guid affiliateId, Guid id)
        => await _context.CommunityPrograms.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);

    public async Task<Maalca.Domain.Entities.CommunityProgram> CreateProgramAsync(Guid affiliateId, Maalca.Domain.Entities.CommunityProgram program)
    {
        program.AffiliateId = affiliateId;
        program.Id = Guid.NewGuid();
        program.CreatedAt = DateTime.UtcNow;
        _context.CommunityPrograms.Add(program);
        await _context.SaveChangesAsync();
        return program;
    }

    public async Task<Maalca.Domain.Entities.CommunityProgram?> UpdateProgramAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.CommunityProgram program)
    {
        var existing = await _context.CommunityPrograms.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Title = program.Title;
        existing.TitleEn = program.TitleEn;
        existing.Description = program.Description;
        existing.DescriptionEn = program.DescriptionEn;
        existing.ImageUrl = program.ImageUrl;
        existing.GoalAmount = program.GoalAmount;
        existing.Capacity = program.Capacity;
        existing.Schedule = program.Schedule;
        existing.WeekDays = program.WeekDays;
        existing.VolunteersNeeded = program.VolunteersNeeded;
        existing.IsActive = program.IsActive;
        existing.SortOrder = program.SortOrder;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteProgramAsync(Guid affiliateId, Guid id)
    {
        var program = await _context.CommunityPrograms.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (program == null) return false;
        _context.CommunityPrograms.Remove(program);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class CausaService : ICausaService
{
    private static readonly string[] ValidTypes = { "money", "time", "in_kind" };

    private readonly AppDbContext _context;

    public CausaService(AppDbContext context) => _context = context;

    private static void Validate(Maalca.Domain.Entities.Causa causa)
    {
        if (string.IsNullOrWhiteSpace(causa.Title) || causa.Title.Length > 200)
            throw new ArgumentException("Causas: title is required (máx. 200 caracteres).");
        if (!ValidTypes.Contains(causa.Type))
            throw new ArgumentException("Causas: type debe ser money, time o in_kind.");
        if (causa.Description?.Length > 500)
            throw new ArgumentException("Causas: description máx. 500 caracteres.");
        if (causa.GoalAmount is < 0 || causa.CurrentAmount is < 0)
            throw new ArgumentException("Causas: goalAmount/currentAmount no pueden ser negativos.");
    }

    public async Task<List<Maalca.Domain.Entities.Causa>> GetCausasAsync(Guid affiliateId, bool activeOnly = false)
    {
        var query = _context.Causas.Where(c => c.AffiliateId == affiliateId);
        if (activeOnly) query = query.Where(c => c.IsActive);
        return await query.OrderBy(c => c.SortOrder).ToListAsync();
    }

    public async Task<Maalca.Domain.Entities.Causa?> GetCausaAsync(Guid affiliateId, Guid id)
        => await _context.Causas.FirstOrDefaultAsync(c => c.Id == id && c.AffiliateId == affiliateId);

    public async Task<Maalca.Domain.Entities.Causa> CreateCausaAsync(Guid affiliateId, Maalca.Domain.Entities.Causa causa)
    {
        Validate(causa);
        // Mismo límite que antes tenía AffiliateService para el array JSON (máx. 20 causas).
        var count = await _context.Causas.CountAsync(c => c.AffiliateId == affiliateId);
        if (count >= 20)
            throw new ArgumentException("Causas: máximo 20 causas.");

        causa.AffiliateId = affiliateId;
        causa.Id = Guid.NewGuid();
        causa.SortOrder = count;
        causa.IsActive = true;
        causa.CreatedAt = DateTime.UtcNow;
        causa.CurrentAmountUpdatedAt = causa.CurrentAmount.HasValue ? causa.CreatedAt : null;
        _context.Causas.Add(causa);
        await _context.SaveChangesAsync();
        return causa;
    }

    public async Task<Maalca.Domain.Entities.Causa?> UpdateCausaAsync(Guid affiliateId, Guid id, Maalca.Domain.Entities.Causa causa)
    {
        Validate(causa);
        var existing = await _context.Causas.FirstOrDefaultAsync(c => c.Id == id && c.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Title = causa.Title;
        existing.Type = causa.Type;
        existing.Description = causa.Description;
        existing.GoalAmount = causa.GoalAmount;
        // Solo un cambio real del monto mueve la fecha: editar el texto no lo "refresca".
        if (existing.CurrentAmount != causa.CurrentAmount)
            existing.CurrentAmountUpdatedAt = causa.CurrentAmount.HasValue ? DateTime.UtcNow : null;
        existing.CurrentAmount = causa.CurrentAmount;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteCausaAsync(Guid affiliateId, Guid id)
    {
        var causa = await _context.Causas.FirstOrDefaultAsync(c => c.Id == id && c.AffiliateId == affiliateId);
        if (causa == null) return false;
        _context.Causas.Remove(causa);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class InventoryService : IInventoryService
{
    private readonly AppDbContext _context;
    private readonly IPlanLimitService _planLimit;

    public InventoryService(AppDbContext context, IPlanLimitService planLimit)
    {
        _context = context;
        _planLimit = planLimit;
    }

    public async Task<PaginatedResponse<InventoryItem>> GetInventoryAsync(Guid affiliateId, string? category = null, string? status = null, int page = 1, string? search = null, bool? lowStock = null)
    {
        var query = _context.InventoryItems.Where(i => i.AffiliateId == affiliateId);
        if (!string.IsNullOrEmpty(category)) query = query.Where(i => i.Category == category);
        if (!string.IsNullOrEmpty(status)) query = query.Where(i => i.Status == status);
        // Búsqueda por nombre (case-insensitive) y filtro "solo stock bajo" — antes solo existían
        // category/status, así que un negocio con más de 20 items (una sola página) no tenía
        // forma de encontrar un item específico sin pasar de página a página.
        if (!string.IsNullOrEmpty(search))
            query = query.Where(i =>
                EF.Functions.ILike(i.Name, $"%{search}%") ||
                (i.Barcode != null && EF.Functions.ILike(i.Barcode, $"%{search}%")) ||
                (i.InternalCode != null && EF.Functions.ILike(i.InternalCode, $"%{search}%")));
        if (lowStock == true) query = query.Where(i => i.TrackStock && i.Quantity <= i.MinStock);
        var total = await query.CountAsync();
        var data = await query.OrderBy(i => i.Name).Skip((page - 1) * 20).Take(20).ToListAsync();
        return new PaginatedResponse<InventoryItem> { Data = data, Total = total, Page = page, TotalPages = (int)Math.Ceiling((double)total / 20) };
    }

    public async Task<InventoryItem?> GetInventoryItemAsync(Guid affiliateId, Guid id)
        => await _context.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);

    public async Task<InventoryItem> CreateInventoryItemAsync(Guid affiliateId, InventoryItem item)
    {
        item.AffiliateId = affiliateId;
        item.Id = Guid.NewGuid();
        item.CreatedAt = DateTime.UtcNow;
        // Siempre queda un código interno, tenga o no Barcode de fábrica — así el negocio puede
        // identificar el item aunque el producto no venga con UPC/EAN propio.
        if (string.IsNullOrWhiteSpace(item.InternalCode))
            item.InternalCode = $"INT-{item.Id.ToString()[..8].ToUpperInvariant()}";
        item.Barcode = string.IsNullOrWhiteSpace(item.Barcode) ? null : item.Barcode.Trim();
        _context.InventoryItems.Add(item);
        await _context.SaveChangesAsync();
        return item;
    }

    public async Task<InventoryItem?> UpdateInventoryItemAsync(Guid affiliateId, Guid id, InventoryItem item)
    {
        var existing = await _context.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Name = item.Name;
        existing.NameEn = string.IsNullOrWhiteSpace(item.NameEn) ? null : item.NameEn.Trim();
        existing.Description = item.Description;
        existing.DescriptionEn = string.IsNullOrWhiteSpace(item.DescriptionEn) ? null : item.DescriptionEn.Trim();
        existing.Category = item.Category;
        // Con rastreo por lote o serie la existencia sale de lotes y unidades (StockLedger), no se escribe a mano.
        if (existing.TrackingMode == InventoryTrackingModes.None) existing.Quantity = item.Quantity;
        existing.MinStock = item.MinStock;
        existing.UnitPrice = item.UnitPrice;
        existing.Unit = string.IsNullOrWhiteSpace(item.Unit) ? existing.Unit : item.Unit;
        existing.Status = item.Status;
        existing.Barcode = string.IsNullOrWhiteSpace(item.Barcode) ? null : item.Barcode.Trim();
        // InternalCode nunca se pisa desde el form — es fijo desde que se crea el item.
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    /// <summary>Borrar un ingrediente que está en la receta de uno o más platos dejaba el vínculo
    /// desaparecer en cascada sin avisar — el plato seguía vendiéndose pero dejaba de descontar
    /// ese ingrediente. Ahora se bloquea con un mensaje claro (qué platos lo usan) hasta que se
    /// quite de la receta primero.</summary>
    public async Task<bool> DeleteInventoryItemAsync(Guid affiliateId, Guid id)
    {
        var item = await _context.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);
        if (item == null) return false;

        var usedInDishes = await _context.ProductIngredients
            .Where(pi => pi.InventoryItemId == id)
            .Include(pi => pi.Product)
            .Where(pi => pi.Product != null)
            .Select(pi => pi.Product!.Name)
            .Distinct()
            .ToListAsync();
        // Recetas de Comunidad (RecipeIngredient, también FK Restrict) — mismo bloqueo explícito.
        usedInDishes.AddRange(await _context.RecipeIngredients
            .Where(ri => ri.InventoryItemId == id)
            .Select(ri => ri.Recipe!.Name)
            .Distinct()
            .ToListAsync());
        if (usedInDishes.Count > 0)
            throw new InvalidOperationException(
                $"No se puede eliminar \"{item.Name}\": está en la receta de {string.Join(", ", usedInDishes)}. Quítalo de esa receta primero.");

        // Producto de ejemplo con lotes o series de ejemplo y sin ventas reales: se borra entero (datos demo).
        if (item.IsDemo
            && !await _context.InventoryLots.AnyAsync(l => l.InventoryItemId == id && !l.IsDemo)
            && !await _context.Assets.AnyAsync(a => a.InventoryItemId == id && !a.IsDemo)
            && !await _context.InventoryMovements.AnyAsync(m => m.InventoryItemId == id
                && (m.OrderId != null || m.InvoiceId != null || m.DeliveryId != null || m.ComboServingId != null)))
        {
            await using var tx = _context.Database.CurrentTransaction is null ? await _context.Database.BeginTransactionAsync() : null;
            var receiptIds = await _context.InventoryReceiptLines.Where(l => l.InventoryItemId == id).Select(l => l.ReceiptId).Distinct().ToListAsync();
            await _context.InventoryMovements.Where(m => m.InventoryItemId == id).ExecuteDeleteAsync();
            await _context.Assets.Where(a => a.InventoryItemId == id).ExecuteDeleteAsync();
            await _context.InventoryReceiptLines.Where(l => l.InventoryItemId == id).ExecuteDeleteAsync();
            await _context.InventoryLots.Where(l => l.InventoryItemId == id).ExecuteDeleteAsync();
            await _context.InventoryReceipts.Where(r => receiptIds.Contains(r.Id) && r.IsDemo && !r.Lines.Any()).ExecuteDeleteAsync();
            _context.InventoryItems.Remove(item);
            await _context.SaveChangesAsync();
            if (tx is not null) await tx.CommitAsync();
            return true;
        }

        // Con lotes o unidades por serie no se borra: se archiva, para no perder la trazabilidad (las llaves son Restrict).
        if (await _context.InventoryLots.AnyAsync(l => l.InventoryItemId == id) || await _context.Assets.AnyAsync(a => a.InventoryItemId == id))
        {
            item.Status = "Archived";
            item.IsPubliclyVisible = false;
            item.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        _context.InventoryItems.Remove(item);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<InventoryMovement> CreateMovementAsync(Guid affiliateId, InventoryMovement movement)
    {
        var item = await _context.InventoryItems.FindAsync(movement.InventoryItemId);
        if (item == null || item.AffiliateId != affiliateId)
            throw new InvalidOperationException("Inventory item not found");
        if (item.TrackingMode != InventoryTrackingModes.None)
            throw new InvalidOperationException("Este producto se lleva por lote o serie: registra entradas con una recepción y salidas o conteos desde el lote.");

        // Movimiento manual del dueño: pasa por StockLedger como todos (negocio, motivo "adjustment" y la misma regla
        // de siempre: entrada suma, salida resta sin bajar de 0). Lo que vino del cliente solo aporta tipo, cantidad y nota.
        var created = movement.Type == "in"
            ? StockLedger.Receive(_context, item, movement.Quantity, StockSource.Adjustment(), movement.Notes)
            : StockLedger.Issue(_context, item, movement.Quantity, StockSource.Adjustment(), movement.Notes);
        await _context.SaveChangesAsync();
        return created;
    }

    // Tarea: historial de movimientos — antes se guardaban pero no había forma de volver a verlos.
    public async Task<PaginatedResponse<InventoryMovement>> GetMovementsAsync(Guid affiliateId, Guid itemId, int page = 1)
    {
        var itemBelongs = await _context.InventoryItems.AnyAsync(i => i.Id == itemId && i.AffiliateId == affiliateId);
        if (!itemBelongs) return new PaginatedResponse<InventoryMovement> { Data = new List<InventoryMovement>(), Total = 0, Page = page, TotalPages = 0 };

        var query = _context.InventoryMovements.Where(m => m.InventoryItemId == itemId);
        var total = await query.CountAsync();
        var data = await query.OrderByDescending(m => m.CreatedAt).Skip((page - 1) * 20).Take(20).ToListAsync();
        return new PaginatedResponse<InventoryMovement> { Data = data, Total = total, Page = page, TotalPages = (int)Math.Ceiling((double)total / 20) };
    }

    // Tarea: resumen (valor total + stock bajo) — usado por Inventario y por la alerta del Dashboard.
    public async Task<InventorySummaryDto> GetSummaryAsync(Guid affiliateId)
    {
        var items = await _context.InventoryItems.Where(i => i.AffiliateId == affiliateId).ToListAsync();
        // Un item con el seguimiento de stock apagado no tiene cantidad real: su Quantity es 0 porque
        // nadie la lleva, no porque se haya agotado. Contarlo como "stock bajo" llena el panel de
        // alertas falsas (un catálogo importado sin inventario salía 646 de 646 en bajo).
        var tracked = items.Where(i => i.TrackStock).ToList();
        var totalValue = tracked.Sum(i => i.Quantity * i.UnitPrice);
        var low = tracked.Where(i => i.Quantity <= i.MinStock).OrderBy(i => i.Name).ToList();
        return new InventorySummaryDto(
            totalValue,
            items.Count,
            low.Count,
            low.Select(i => new LowStockItemDto(i.Id, i.Name, i.Quantity, i.MinStock, i.Unit)).ToList(),
            tracked.Count);
    }

    public async Task<List<InventoryPhotoIndexDto>> GetPhotoIndexAsync(Guid affiliateId)
    {
        return await _context.InventoryItems
            .Where(i => i.AffiliateId == affiliateId)
            .OrderBy(i => i.Name)
            .Select(i => new InventoryPhotoIndexDto(
                i.Id, i.Name, i.Barcode, i.InternalCode,
                (i.ImageUrl != null && i.ImageUrl != "") || (i.Images != null && i.Images != "" && i.Images != "[]")))
            .ToListAsync();
    }

    // Tarea: exportar CSV — carga inicial/backup manual sin depender de agregar item por item.
    public async Task<string> ExportCsvAsync(Guid affiliateId)
    {
        var items = await _context.InventoryItems
            .Where(i => i.AffiliateId == affiliateId)
            .OrderBy(i => i.Name)
            .ToListAsync();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Nombre,Categoria,Cantidad,Unidad,StockMinimo,PrecioUnitario,Estado");
        foreach (var i in items)
        {
            sb.AppendLine(string.Join(",",
                CsvEscape(i.Name),
                CsvEscape(i.Category ?? ""),
                i.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                CsvEscape(i.Unit),
                i.MinStock.ToString(System.Globalization.CultureInfo.InvariantCulture),
                i.UnitPrice.ToString(System.Globalization.CultureInfo.InvariantCulture),
                CsvEscape(i.Status)));
        }
        return sb.ToString();
    }

    // Importar CSV. Acepta la cabecera que produce ExportCsvAsync (Nombre,Categoria,Cantidad,Unidad,
    // StockMinimo,PrecioUnitario,Estado) y además columnas por NOMBRE en cualquier orden (es/en):
    // Descripcion, PrecioAnterior (oferta), Foto (URL http/https) y ControlarStock. Sin cabecera se
    // usa el orden posicional del export. Filas sin Nombre se saltan.
    // Duplicados: una fila cuyo nombre (sin importar mayúsculas, tildes ni espacios de más) ya existe
    // en el inventario NO se crea otra vez. Según `mode`:
    //   "preview" -> no escribe nada; informa qué se crearía y qué filas son duplicadas (Duplicates).
    //   "skip"    -> crea los nuevos y deja los duplicados como están.
    //   "update"  -> crea los nuevos y actualiza los duplicados con las columnas que trae el CSV
    //                (una celda vacía no borra el valor actual).
    // Un nombre repetido dentro del mismo archivo cuenta solo la primera vez. En Retail el catálogo
    // público ES InventoryItem: los items importados quedan visibles y se respeta el tope del plan
    // (solo cuentan los items NUEVOS).
    public async Task<InventoryCsvImportResultDto> ImportCsvAsync(Guid affiliateId, string csvContent, string mode = "skip")
    {
        var dryRun = mode == "preview";
        var update = mode == "update";
        var lines = csvContent.Replace("\r\n", "\n").Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();
        if (lines.Count == 0)
            return new InventoryCsvImportResultDto(0, 0, new List<string>(), DryRun: dryRun);

        var errors = new List<string>();
        var duplicates = new List<InventoryCsvDuplicateDto>();
        var created = 0;
        var updated = 0;
        var skipped = 0;
        var now = DateTime.UtcNow;

        var affiliate = await _context.Affiliates.FindAsync(affiliateId);
        var isRetail = affiliate?.BusinessType == Maalca.Domain.Enums.BusinessType.Retail;
        var remaining = int.MaxValue;
        if (isRetail && affiliate is not null)
        {
            var max = _planLimit.GetMaxItems(affiliate);
            if (max != int.MaxValue)
                remaining = Math.Max(0, max - await _planLimit.GetCurrentItemCountAsync(affiliateId));
        }

        // Items existentes por nombre normalizado (si hay varios con el mismo nombre, el más antiguo).
        var existingByName = new Dictionary<string, InventoryItem>();
        foreach (var existing in await _context.InventoryItems
                     .Where(i => i.AffiliateId == affiliateId)
                     .OrderBy(i => i.CreatedAt)
                     .ToListAsync())
        {
            var key = NormalizeName(existing.Name);
            if (key.Length > 0) existingByName.TryAdd(key, existing);
        }
        var seenInFile = new HashSet<string>();

        // Salta la primera línea si parece cabecera (contiene "Nombre" o "Name").
        var hasHeader = lines[0].Contains("Nombre", StringComparison.OrdinalIgnoreCase) || lines[0].Contains("Name", StringComparison.OrdinalIgnoreCase);
        var startIndex = hasHeader ? 1 : 0;

        // Mapa campo -> índice de columna. Con cabecera, por nombre normalizado; sin ella, posicional.
        var map = new Dictionary<string, int>
        {
            ["name"] = 0, ["category"] = 1, ["quantity"] = 2, ["unit"] = 3, ["minstock"] = 4, ["price"] = 5, ["status"] = 6,
        };
        if (hasHeader)
        {
            map.Clear();
            var headers = ParseCsvLine(lines[0]);
            var aliases = new Dictionary<string, string[]>
            {
                ["name"] = new[] { "nombre", "name" },
                // "categories" = exportación de items de Clover (si trae varias, se usa la primera).
                ["category"] = new[] { "categoria", "category", "categories", "categorias" },
                ["quantity"] = new[] { "cantidad", "quantity", "stock", "qty" },
                ["unit"] = new[] { "unidad", "unit" },
                ["minstock"] = new[] { "stockminimo", "minstock", "minimo", "minimum" },
                ["price"] = new[] { "preciounitario", "precio", "price", "unitprice" },
                ["status"] = new[] { "estado", "status" },
                ["description"] = new[] { "descripcion", "description" },
                // Traducción de la ficha al OTRO idioma: negocio en español → inglés; negocio en inglés → español
                // (misma convención que NameEn/DescriptionEn en el formulario del catálogo).
                ["nameen"] = new[] { "nombreen", "nameen", "nombreingles", "englishname", "traduccionnombre", "translationname", "nametranslation" },
                ["descriptionen"] = new[] { "descripcionen", "descriptionen", "descripcioningles", "englishdescription", "traducciondescripcion", "translationdescription", "descriptiontranslation" },
                ["compare"] = new[] { "precioanterior", "precioantes", "compareatprice", "compareprice", "was", "wasprice" },
                ["image"] = new[] { "foto", "imagen", "image", "imageurl", "fotourl" },
                ["track"] = new[] { "controlarstock", "controlarinventario", "trackstock" },
                // Tienda (Retail) — mismos campos que "Detalles de tienda y envío" del formulario.
                ["brand"] = new[] { "marca", "brand" },
                ["variantgroup"] = new[] { "productobase", "base", "baseproduct", "variantgroup", "grupo" },
                ["variant"] = new[] { "variante", "tamano", "size", "variant", "presentacion" },
                ["weight"] = new[] { "pesooz", "peso", "weightoz", "weight" },
                ["hazmat"] = new[] { "peligroso", "inflamable", "hazmat" },
                // Juguetes: "si"/"piezas" = piezas pequeñas; o el token exacto (small_parts, small_ball, marble, balloon).
                ["choking"] = new[] { "asfixia", "advertenciaasfixia", "choking", "chokingwarning" },
                ["featured"] = new[] { "destacado", "featured" },
                ["popular"] = new[] { "popular" },
                ["minqty"] = new[] { "minimopedido", "minqty", "minorderqty" },
                ["multiple"] = new[] { "multiplo", "multiplos", "casepack", "multiple" },
                ["maxqty"] = new[] { "maximopedido", "maxqty", "maxperorder" },
                // Precio por cantidad: "6:24.99; 12:22.50" (desde 6 u. a 24.99 c/u, desde 12 a 22.50).
                ["volumetiers"] = new[] { "preciovolumen", "preciosporvolumen", "escalones", "volumetiers", "tiers", "volumepricing" },
                ["priceonrequest"] = new[] { "preciobajoconsulta", "cotizar", "soloconcotizacion", "priceonrequest", "quoteonly" },
                // Código de barras: "Product Code" / "SKU" de la exportación de Clover.
                ["barcode"] = new[] { "codigodebarras", "codigobarras", "barcode", "upc", "productcode", "sku" },
                ["cost"] = new[] { "costo", "cost", "unitcost" },
                // Clover: Hidden = "Yes" → producto oculto (inactivo en la tienda).
                ["hidden"] = new[] { "oculto", "hidden" },
            };
            for (var h = 0; h < headers.Count; h++)
            {
                var key = NormalizeHeader(headers[h]);
                foreach (var kv in aliases)
                    if (!map.ContainsKey(kv.Key) && kv.Value.Contains(key)) { map[kv.Key] = h; break; }
            }
            if (!map.ContainsKey("name")) map["name"] = 0;
        }

        string? Cell(List<string> cols, string field) =>
            map.TryGetValue(field, out var idx) && idx < cols.Count && !string.IsNullOrWhiteSpace(cols[idx]) ? cols[idx].Trim() : null;
        static bool Yes(string? v) => v?.Trim().ToLowerInvariant() is "si" or "sí" or "yes" or "true" or "1" or "x";
        static int? Int(string? v) => int.TryParse(v?.Trim(), out var n) && n > 0 ? n : null;

        // Campos de tienda: solo se tocan las columnas que vienen en el archivo (lo demás se conserva).
        void ApplyRetailCells(InventoryItem item, List<string> cols, int rowNum)
        {
            var current = Maalca.Application.Common.RetailAttributes.From(item) ?? new RetailAttributesDto();
            var next = current with
            {
                Brand = Cell(cols, "brand") ?? current.Brand,
                VariantGroup = Cell(cols, "variantgroup") ?? current.VariantGroup,
                VariantLabel = Cell(cols, "variant") ?? current.VariantLabel,
                WeightOz = ParseMoney(Cell(cols, "weight")) ?? current.WeightOz,
                Hazmat = Cell(cols, "hazmat") is { } hz ? (Yes(hz) ? Maalca.Application.Common.RetailAttributes.HazmatLimitedQuantity : null) : current.Hazmat,
                MinOrderQty = Int(Cell(cols, "minqty")) ?? current.MinOrderQty,
                OrderQtyMultiple = Int(Cell(cols, "multiple")) ?? current.OrderQtyMultiple,
                MaxPerOrder = Int(Cell(cols, "maxqty")) ?? current.MaxPerOrder,
                VolumeTiers = Cell(cols, "volumetiers") is { } vt ? (IReadOnlyList<VolumeTierDto>?)ParseTierCell(vt) : current.VolumeTiers,
                PriceOnRequest = Cell(cols, "priceonrequest") is { } por ? Yes(por) : current.PriceOnRequest,
                ChokingWarning = Cell(cols, "choking") is { } ch
                    ? (Yes(ch) || ch.Trim().ToLowerInvariant() is "piezas" or "piezaspequenas" ? "small_parts"
                        : ch.Trim().ToLowerInvariant() is "no" or "none" ? null : ch.Trim().ToLowerInvariant())
                    : current.ChokingWarning,
            };
            try { Maalca.Application.Common.RetailAttributes.Apply(item, next); }
            catch (ArgumentException ex) { errors.Add($"Fila {rowNum}: {ex.Message} (se ignoraron los datos de tienda)."); }
            if (Cell(cols, "featured") is { } f) item.Featured = Yes(f);
            if (Cell(cols, "popular") is { } pop) item.Popular = Yes(pop);
            if (Cell(cols, "barcode") is { } bc) item.Barcode = bc;
            if (ParseMoney(Cell(cols, "cost")) is { } cost) item.UnitCost = cost;
            if (Cell(cols, "hidden") is { } hid && Yes(hid)) item.Status = "Inactive";
        }
        // Clover separa varias categorías con coma dentro de la celda: se queda la primera.
        string? CategoryCell(List<string> cols) => Cell(cols, "category")?.Split(',')[0].Trim() is { Length: > 0 } c ? c : null;

        for (var lineIndex = startIndex; lineIndex < lines.Count; lineIndex++)
        {
            var cols = ParseCsvLine(lines[lineIndex]);
            var rowNum = lineIndex + 1;
            var name = Cell(cols, "name");
            if (name is null)
            {
                errors.Add($"Fila {rowNum}: falta el nombre, se saltó.");
                continue;
            }

            var nameKey = NormalizeName(name);
            if (!seenInFile.Add(nameKey))
            {
                errors.Add($"Fila {rowNum}: \"{name}\" está repetido en el archivo; se saltó.");
                continue;
            }

            var compare = ParseMoney(Cell(cols, "compare"));
            var imageUrl = Cell(cols, "image");
            var imageValid = imageUrl is null
                || imageUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || imageUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var trackCell = Cell(cols, "track")?.ToLowerInvariant();
            var track = trackCell is "si" or "sí" or "yes" or "true" or "1";

            // Duplicado: ya existe un item con ese nombre.
            if (existingByName.TryGetValue(nameKey, out var found))
            {
                duplicates.Add(new InventoryCsvDuplicateDto(rowNum, name, found.UnitPrice, ParseMoney(Cell(cols, "price"))));
                if (!update) { skipped++; continue; }
                if (dryRun) continue;

                if (!imageValid)
                {
                    errors.Add($"Fila {rowNum}: la foto debe ser un enlace http(s); se dejó la foto actual.");
                    imageUrl = null;
                }
                var desc = Cell(cols, "description"); if (desc is not null) found.Description = desc;
                var nameEn = Cell(cols, "nameen"); if (nameEn is not null) found.NameEn = nameEn;
                var descEn = Cell(cols, "descriptionen"); if (descEn is not null) found.DescriptionEn = descEn;
                var cat = CategoryCell(cols); if (cat is not null) found.Category = cat;
                var qty = ParseMoney(Cell(cols, "quantity")); if (qty is not null && found.TrackingMode == InventoryTrackingModes.None) found.Quantity = qty.Value;
                var unit = Cell(cols, "unit"); if (unit is not null) found.Unit = unit;
                var min = ParseMoney(Cell(cols, "minstock")); if (min is not null) found.MinStock = min.Value;
                var price = ParseMoney(Cell(cols, "price")); if (price is not null) found.UnitPrice = price.Value;
                if (Cell(cols, "compare") is not null) found.CompareAtPrice = compare > 0 ? compare : null;
                if (imageUrl is not null) found.ImageUrl = imageUrl;
                if (trackCell is not null) found.TrackStock = track;
                var status = Cell(cols, "status"); if (status is not null) found.Status = status;
                if (isRetail) ApplyRetailCells(found, cols, rowNum);
                found.UpdatedAt = now;
                updated++;
                continue;
            }

            if (created >= remaining)
            {
                errors.Add($"Fila {rowNum}: se alcanzó el límite de items de tu plan; no se importó.");
                continue;
            }
            if (!imageValid)
            {
                errors.Add($"Fila {rowNum}: la foto debe ser un enlace http(s); se importó sin foto.");
                imageUrl = null;
            }

            if (!dryRun)
            {
                var newItem = new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    AffiliateId = affiliateId,
                    Name = name,
                    Description = Cell(cols, "description"),
                    NameEn = Cell(cols, "nameen"),
                    DescriptionEn = Cell(cols, "descriptionen"),
                    Category = CategoryCell(cols),
                    Quantity = ParseMoney(Cell(cols, "quantity")) ?? 0m,
                    Unit = Cell(cols, "unit") ?? "unidad",
                    MinStock = ParseMoney(Cell(cols, "minstock")) ?? 0m,
                    UnitPrice = ParseMoney(Cell(cols, "price")) ?? 0m,
                    CompareAtPrice = compare > 0 ? compare : null,
                    TrackStock = track,
                    ImageUrl = imageUrl,
                    Status = Cell(cols, "status") ?? "Active",
                    IsPubliclyVisible = isRetail,
                    CreatedAt = now,
                };
                // Mismo código interno que al crear a mano (CreateInventoryItemAsync): ningún item queda sin código.
                newItem.InternalCode = $"INT-{newItem.Id.ToString()[..8].ToUpperInvariant()}";
                if (isRetail) ApplyRetailCells(newItem, cols, rowNum);
                // Un producto sin precio (en Clover suelen ser apuntes de caja, clientes o atajos) entra OCULTO:
                // el dueño lo revisa y lo publica a mano desde Catálogo. Nunca sale a la tienda pública con $0
                // por accidente. Excepción: "precio bajo consulta" — no tiene precio a propósito y no se vende
                // por carrito, así que entra visible como cualquier otro producto.
                if (newItem.UnitPrice <= 0 && !newItem.PriceOnRequest) newItem.IsPubliclyVisible = false;
                _context.InventoryItems.Add(newItem);
            }
            created++;
        }

        if (!dryRun && (created > 0 || updated > 0))
            await _context.SaveChangesAsync();

        return new InventoryCsvImportResultDto(created, errors.Count, errors, updated, skipped, duplicates, dryRun);
    }

    // Nombre comparable: sin tildes, minúsculas y espacios colapsados ("Jabón  de Rosas" == "jabon de rosas").
    private static string NormalizeName(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        var pendingSpace = false;
        foreach (var c in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { pendingSpace = sb.Length > 0; continue; }
            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    // "Categoría" -> "categoria", "Stock mínimo" -> "stockminimo".
    private static string NormalizeHeader(string value)
    {
        var decomposed = value.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var c in decomposed)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                sb.Append(c);
        return sb.ToString();
    }

    /// <summary>"6:24.99; 12:22.50" → escalones. Un trozo ilegible se ignora; "no"/"0" = quitar escalones.</summary>
    private static List<VolumeTierDto> ParseTierCell(string value)
    {
        var tiers = new List<VolumeTierDto>();
        foreach (var part in value.Split(new[] { ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split(new[] { ':', '=' }, 2, StringSplitOptions.TrimEntries);
            if (kv.Length == 2 && int.TryParse(kv[0].Trim('+', 'u', 'U', ' '), out var q) && ParseMoney(kv[1]) is decimal p)
                tiers.Add(new VolumeTierDto(q, p));
        }
        return tiers;
    }

    // Número del CSV: "12.50" o "12,50" (coma decimal con 1-2 decimales); "1,250" se lee como miles.
    private static decimal? ParseMoney(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().TrimStart('$');
        var comma = v.LastIndexOf(',');
        if (comma >= 0 && !v.Contains('.') && v.Length - comma - 1 is 1 or 2)
            v = v.Remove(comma, 1).Insert(comma, ".");
        return decimal.TryParse(v, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else current.Append(c);
            }
            else
            {
                if (c == '"') inQuotes = true;
                else if (c == ',') { result.Add(current.ToString()); current.Clear(); }
                else current.Append(c);
            }
        }
        result.Add(current.ToString());
        return result;
    }

    public async Task<List<RecipeItemDto>> GetRecipeAsync(Guid affiliateId, Guid productId)
    {
        var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == productId && p.AffiliateId == affiliateId);
        if (product == null) return new List<RecipeItemDto>();

        return await _context.ProductIngredients
            .Where(pi => pi.ProductId == productId)
            .Include(pi => pi.InventoryItem)
            .Where(pi => pi.InventoryItem != null)
            .Select(pi => new RecipeItemDto(pi.InventoryItemId, pi.InventoryItem!.Name, pi.Quantity))
            .ToListAsync();
    }

    public async Task<List<RecipeItemDto>> SetRecipeAsync(Guid affiliateId, Guid productId, List<RecipeItemInput> items)
    {
        var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == productId && p.AffiliateId == affiliateId);
        if (product == null)
            throw new InvalidOperationException("Product not found");

        // Validar que todos los InventoryItem pertenezcan al mismo afiliado — evita que un dueño
        // enlace, sea por error o manipulando el request, un ingrediente de otro negocio.
        var itemIds = items.Select(i => i.InventoryItemId).Distinct().ToList();
        var validIds = await _context.InventoryItems
            .Where(inv => inv.AffiliateId == affiliateId && itemIds.Contains(inv.Id))
            .Select(inv => inv.Id)
            .ToListAsync();
        var invalid = itemIds.Except(validIds).ToList();
        if (invalid.Count > 0)
            throw new InvalidOperationException("One or more inventory items were not found for this affiliate");

        var existing = await _context.ProductIngredients.Where(pi => pi.ProductId == productId).ToListAsync();
        _context.ProductIngredients.RemoveRange(existing);

        var now = DateTime.UtcNow;
        foreach (var item in items)
        {
            _context.ProductIngredients.Add(new ProductIngredient
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                InventoryItemId = item.InventoryItemId,
                Quantity = item.Quantity,
                CreatedAt = now,
            });
        }

        await _context.SaveChangesAsync();
        return await GetRecipeAsync(affiliateId, productId);
    }
}

public class QueueService : IQueueService
{
    private readonly AppDbContext _context;
    private readonly IQueueRealtimeNotifier _realtime;
    private readonly ICustomerService _customerService;

    public QueueService(AppDbContext context, IQueueRealtimeNotifier realtime, ICustomerService customerService)
    {
        _context = context;
        _realtime = realtime;
        _customerService = customerService;
    }

    // Bug real reportado en producción (2026-08-19): "waiting" solo traía a los que esperan
    // turno, así que QueueContent.tsx nunca recibía las entradas "in_service" — la sección
    // "Atendiendo ahora" (con el botón Completar) nunca tenía datos para mostrar, tanto en el
    // fetch inicial como en el broadcast de SignalR (NotifyQueueUpdatedAsync llama a este mismo
    // método). Resultado: al tocar "Llamar" la persona simplemente desaparecía de la pantalla en
    // vez de pasar a "Atendiendo ahora". El frontend ya filtra por status para las dos secciones
    // (waiting/in_service) — solo hacía falta que el backend le mandara ambas.
    public async Task<List<QueueEntry>> GetQueueAsync(Guid affiliateId)
        => await _context.QueueEntries.AsNoTracking()
            .Where(q => q.AffiliateId == affiliateId && (q.Status == "waiting" || q.Status == "in_service"))
            .Include(q => q.Service).Include(q => q.AssignedTo)
            .OrderBy(q => q.Position).ToListAsync();

    public async Task<QueueEntry> AddToQueueAsync(Guid affiliateId, QueueEntry entry)
    {
        var maxPosition = await _context.QueueEntries.Where(q => q.AffiliateId == affiliateId && q.Status == "waiting")
            .MaxAsync(q => (int?)q.Position) ?? 0;

        entry.AffiliateId = affiliateId;
        entry.Id = Guid.NewGuid();
        entry.Position = maxPosition + 1;
        entry.Status = "waiting";
        entry.CreatedAt = DateTime.UtcNow;

        // Tarea #244 — cubre tanto el walk-in público (PublicBookingService) como el que agrega
        // el staff manualmente desde /space/{slug}/queue, ambos pasan por acá. Sin teléfono no
        // hay con qué deduplicar (Phone es opcional en QueueEntry).
        var customer = await _customerService.ResolveOrCreateCustomerAsync(affiliateId, entry.DisplayName, entry.Phone);
        entry.CustomerId = customer?.Id;

        _context.QueueEntries.Add(entry);
        await _context.SaveChangesAsync();
        await _realtime.NotifyQueueUpdatedAsync(affiliateId, await GetQueueAsync(affiliateId));
        return entry;
    }

    public async Task<QueueEntry?> UpdateQueueEntryAsync(Guid affiliateId, Guid id, string status, Guid? barberId = null)
    {
        var entry = await _context.QueueEntries.FirstOrDefaultAsync(q => q.Id == id && q.AffiliateId == affiliateId);
        if (entry == null) return null;
        var previousStatus = entry.Status;
        entry.Status = status;
        if (barberId.HasValue) entry.AssignedToId = barberId;
        if (status == "in_service") entry.CalledAt = DateTime.UtcNow;
        entry.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        await _realtime.NotifyQueueUpdatedAsync(affiliateId, await GetQueueAsync(affiliateId));

        if (previousStatus != "completed" && entry.Status == "completed" && entry.CustomerId.HasValue)
            await _customerService.MarkVisitCompletedAsync(entry.CustomerId.Value);

        return entry;
    }
}

public class TeamService : ITeamService
{
    private readonly AppDbContext _context;

    public TeamService(AppDbContext context) => _context = context;

    public async Task<List<TeamMember>> GetTeamAsync(Guid affiliateId, string? department = null, string? status = null)
    {
        var query = _context.TeamMembers.Where(t => t.AffiliateId == affiliateId);
        if (!string.IsNullOrEmpty(department)) query = query.Where(t => t.Department == department);
        if (!string.IsNullOrEmpty(status)) query = query.Where(t => t.IsActive.ToString() == status);
        return await query.ToListAsync();
    }

    public async Task<TeamMember?> GetTeamMemberAsync(Guid affiliateId, Guid id)
        => await _context.TeamMembers.FirstOrDefaultAsync(t => t.Id == id && t.AffiliateId == affiliateId);

    public async Task<TeamMember> CreateTeamMemberAsync(Guid affiliateId, TeamMember member)
    {
        member.AffiliateId = affiliateId;
        member.Id = Guid.NewGuid();
        member.CreatedAt = DateTime.UtcNow;
        _context.TeamMembers.Add(member);
        await _context.SaveChangesAsync();
        return member;
    }

    public async Task<TeamMember?> UpdateTeamMemberAsync(Guid affiliateId, Guid id, TeamMember member)
    {
        var existing = await _context.TeamMembers.FirstOrDefaultAsync(t => t.Id == id && t.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Name = member.Name;
        existing.Email = member.Email;
        existing.Phone = member.Phone;
        existing.Role = member.Role;
        existing.Department = member.Department;
        existing.IsActive = member.IsActive;
        existing.PhotoUrl = member.PhotoUrl;
        existing.HourlyRate = member.HourlyRate;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteTeamMemberAsync(Guid affiliateId, Guid id)
    {
        var member = await _context.TeamMembers.FirstOrDefaultAsync(t => t.Id == id && t.AffiliateId == affiliateId);
        if (member == null) return false;
        // Con historia (rutas, vehículo, plantilla, tripulación, ponche u órdenes de servicio) se desactiva en vez de
        // borrarse: borrarlo se llevaría su ponche en cascada y el costo de sus rutas. Sin historia, se borra como antes.
        var hasHistory = await _context.DeliveryRoutes.AnyAsync(r => r.DriverId == id)
            || await _context.Vehicles.AnyAsync(v => v.DriverId == id)
            || await _context.RouteTemplates.AnyAsync(t => t.DriverId == id)
            || await _context.RouteCrewMembers.AnyAsync(c => c.TeamMemberId == id)
            || await _context.TimeEntries.AnyAsync(e => e.TeamMemberId == id)
            || await _context.WorkOrders.AnyAsync(w => w.AssignedTeamMemberId == id || w.DoneByTeamMemberId == id);
        if (hasHistory)
        {
            member.IsActive = false;
            member.UpdatedAt = DateTime.UtcNow;
        }
        else _context.TeamMembers.Remove(member);
        await _context.SaveChangesAsync();
        return true;
    }
}

/// <summary>
/// Ponche de entrada/salida (kiosko público por PIN) + corrección manual + reporte de nómina.
/// El PIN es la única "autenticación" del ponche público — no hay login de empleado, mismo
/// criterio de simplicidad que el resto de los flujos públicos del proyecto.
/// </summary>
public class TimeClockService : ITimeClockService
{
    private readonly AppDbContext _context;

    public TimeClockService(AppDbContext context) => _context = context;

    public async Task<List<PonchePickerMemberDto>?> GetPonchePickerAsync(string slug)
    {
        var affiliate = await _context.Affiliates
            .Where(a => a.Slug == slug)
            .Select(a => new { a.Id })
            .FirstOrDefaultAsync();
        if (affiliate is null) return null;

        return await _context.TeamMembers
            .Where(t => t.AffiliateId == affiliate.Id && t.IsActive && t.PinCode != null)
            .OrderBy(t => t.Name)
            .Select(t => new PonchePickerMemberDto(t.Id, t.Name, t.PhotoUrl))
            .ToListAsync();
    }

    public async Task<ClockResultDto> ClockAsync(string slug, Guid teamMemberId, string pin)
    {
        var affiliate = await _context.Affiliates
            .Where(a => a.Slug == slug)
            .Select(a => new { a.Id })
            .FirstOrDefaultAsync();
        if (affiliate is null)
            throw new KeyNotFoundException();

        var member = await _context.TeamMembers
            .FirstOrDefaultAsync(t => t.Id == teamMemberId && t.AffiliateId == affiliate.Id && t.IsActive);
        if (member is null)
            throw new KeyNotFoundException();
        if (string.IsNullOrEmpty(member.PinCode) || member.PinCode != pin)
            throw new ArgumentException("PIN incorrecto.");

        var openEntry = await _context.TimeEntries
            .Where(e => e.TeamMemberId == teamMemberId && e.AffiliateId == affiliate.Id && e.ClockOut == null)
            .OrderByDescending(e => e.ClockIn)
            .FirstOrDefaultAsync();

        var now = DateTime.UtcNow;

        if (openEntry is not null)
        {
            openEntry.ClockOut = now;
            await _context.SaveChangesAsync();
            var hours = Math.Round((decimal)(now - openEntry.ClockIn).TotalHours, 2);
            return new ClockResultDto("ClockedOut", now, member.Name, hours);
        }

        var entry = new TimeEntry
        {
            Id = Guid.NewGuid(),
            AffiliateId = affiliate.Id,
            TeamMemberId = teamMemberId,
            ClockIn = now,
            Source = "Kiosk",
            CreatedAt = now,
        };
        _context.TimeEntries.Add(entry);
        await _context.SaveChangesAsync();
        return new ClockResultDto("ClockedIn", now, member.Name, null);
    }

    public async Task<List<TimeEntry>> GetTimeEntriesAsync(Guid affiliateId, Guid? teamMemberId, DateTime? from, DateTime? to)
    {
        var query = _context.TimeEntries.AsNoTracking()
            .Include(e => e.TeamMember)
            .Where(e => e.AffiliateId == affiliateId);
        if (teamMemberId.HasValue) query = query.Where(e => e.TeamMemberId == teamMemberId.Value);
        if (from.HasValue) query = query.Where(e => e.ClockIn >= from.Value);
        if (to.HasValue) query = query.Where(e => e.ClockIn <= to.Value);
        return await query.OrderByDescending(e => e.ClockIn).ToListAsync();
    }

    public async Task<TimeEntry?> UpdateTimeEntryAsync(Guid affiliateId, Guid id, UpdateTimeEntryRequest request)
    {
        var entry = await _context.TimeEntries.FirstOrDefaultAsync(e => e.Id == id && e.AffiliateId == affiliateId);
        if (entry is null) return null;
        entry.ClockIn = DateTime.SpecifyKind(request.ClockIn, DateTimeKind.Utc);
        entry.ClockOut = request.ClockOut.HasValue ? DateTime.SpecifyKind(request.ClockOut.Value, DateTimeKind.Utc) : null;
        entry.Notes = request.Notes;
        entry.Source = "Manual";
        entry.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return entry;
    }

    public async Task<bool> DeleteTimeEntryAsync(Guid affiliateId, Guid id)
    {
        var entry = await _context.TimeEntries.FirstOrDefaultAsync(e => e.Id == id && e.AffiliateId == affiliateId);
        if (entry is null) return false;
        _context.TimeEntries.Remove(entry);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<PayrollReportDto> GetPayrollAsync(Guid affiliateId, DateTime from, DateTime to)
    {
        var fromUtc = DateTime.SpecifyKind(from.Date, DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(to.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

        // Solo turnos cerrados (ClockOut != null) — un turno abierto todavía no tiene horas
        // definitivas que pagar, se cuenta en el próximo período una vez se cierre.
        var entries = await _context.TimeEntries.AsNoTracking()
            .Include(e => e.TeamMember)
            .Where(e => e.AffiliateId == affiliateId && e.ClockOut != null && e.ClockIn >= fromUtc && e.ClockIn <= toUtc)
            .ToListAsync();

        // Agrupa por TeamMemberId (no por el objeto TeamMember): con AsNoTracking() cada fila
        // trae su propia instancia de TeamMember sin resolución de identidad, así que agrupar
        // por referencia de objeto partiría erróneamente a un mismo empleado en varios grupos.
        var members = entries
            .Where(e => e.TeamMember is not null)
            .GroupBy(e => e.TeamMemberId)
            .Select(g =>
            {
                var teamMember = g.First().TeamMember!;
                var totalHours = Math.Round((decimal)g.Sum(e => (e.ClockOut!.Value - e.ClockIn).TotalHours), 2);
                var totalPay = teamMember.HourlyRate.HasValue ? Math.Round(totalHours * teamMember.HourlyRate.Value, 2) : (decimal?)null;
                return new PayrollMemberDto(teamMember.Id, teamMember.Name, teamMember.HourlyRate, totalHours, totalPay);
            })
            .OrderBy(m => m.Name)
            .ToList();

        var grandTotal = members.Sum(m => m.TotalPay ?? 0);
        return new PayrollReportDto(fromUtc, toUtc, members, grandTotal);
    }

    public async Task<string> RegeneratePinAsync(Guid affiliateId, Guid teamMemberId)
    {
        var member = await _context.TeamMembers.FirstOrDefaultAsync(t => t.Id == teamMemberId && t.AffiliateId == affiliateId);
        if (member is null) throw new KeyNotFoundException();
        var pin = Random.Shared.Next(0, 10000).ToString("D4");
        member.PinCode = pin;
        member.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return pin;
    }
}

/// <summary>Tareas asignadas a miembros del equipo — tablero simple de tres estados.</summary>
public class StaffTaskService : IStaffTaskService
{
    private readonly AppDbContext _context;

    public StaffTaskService(AppDbContext context) => _context = context;

    public async Task<List<StaffTask>> GetTasksAsync(Guid affiliateId, Guid? teamMemberId, string? status)
    {
        var query = _context.StaffTasks.AsNoTracking()
            .Include(t => t.TeamMember)
            .Where(t => t.AffiliateId == affiliateId);
        if (teamMemberId.HasValue) query = query.Where(t => t.TeamMemberId == teamMemberId.Value);
        if (!string.IsNullOrEmpty(status)) query = query.Where(t => t.Status == status);
        return await query.OrderBy(t => t.Status).ThenBy(t => t.DueDate).ToListAsync();
    }

    public async Task<StaffTask> CreateTaskAsync(Guid affiliateId, StaffTaskRequest request)
    {
        var task = new StaffTask
        {
            Id = Guid.NewGuid(),
            AffiliateId = affiliateId,
            Title = request.Title,
            Description = request.Description,
            TeamMemberId = request.TeamMemberId,
            DueDate = request.DueDate,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
        };
        _context.StaffTasks.Add(task);
        await _context.SaveChangesAsync();
        return task;
    }

    public async Task<StaffTask?> UpdateTaskAsync(Guid affiliateId, Guid id, StaffTaskRequest request)
    {
        var task = await _context.StaffTasks.FirstOrDefaultAsync(t => t.Id == id && t.AffiliateId == affiliateId);
        if (task is null) return null;
        task.Title = request.Title;
        task.Description = request.Description;
        task.TeamMemberId = request.TeamMemberId;
        task.DueDate = request.DueDate;
        task.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return task;
    }

    public async Task<StaffTask?> UpdateTaskStatusAsync(Guid affiliateId, Guid id, string status)
    {
        if (status is not ("Pending" or "InProgress" or "Done"))
            throw new ArgumentException("Estado inválido.");
        var task = await _context.StaffTasks.FirstOrDefaultAsync(t => t.Id == id && t.AffiliateId == affiliateId);
        if (task is null) return null;
        task.Status = status;
        task.CompletedAt = status == "Done" ? DateTime.UtcNow : null;
        task.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return task;
    }

    public async Task<bool> DeleteTaskAsync(Guid affiliateId, Guid id)
    {
        var task = await _context.StaffTasks.FirstOrDefaultAsync(t => t.Id == id && t.AffiliateId == affiliateId);
        if (task is null) return false;
        _context.StaffTasks.Remove(task);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class ProductService : IProductService
{
    private readonly AppDbContext _context;

    public ProductService(AppDbContext context) => _context = context;

    public async Task<PaginatedResponse<Product>> GetProductsAsync(Guid affiliateId, string? category = null, string? status = null)
    {
        var query = _context.Products.Where(p => p.AffiliateId == affiliateId);
        if (!string.IsNullOrEmpty(category)) query = query.Where(p => p.Category == category);
        if (!string.IsNullOrEmpty(status)) query = query.Where(p => p.Status == status);
        var total = await query.CountAsync();
        var data = await query.OrderBy(p => p.Name).ToListAsync();
        return new PaginatedResponse<Product> { Data = data, Total = total, Page = 1, TotalPages = 1 };
    }

    public async Task<Product?> GetProductAsync(Guid affiliateId, Guid id)
        => await _context.Products.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);

    public async Task<Product> CreateProductAsync(Guid affiliateId, Product product)
    {
        product.AffiliateId = affiliateId;
        product.Id = Guid.NewGuid();
        product.CreatedAt = DateTime.UtcNow;
        _context.Products.Add(product);
        await _context.SaveChangesAsync();
        return product;
    }

    public async Task<Product?> UpdateProductAsync(Guid affiliateId, Guid id, Product product)
    {
        var existing = await _context.Products.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (existing == null) return null;
        existing.Name = product.Name;
        existing.Description = product.Description;
        existing.Category = product.Category;
        existing.Price = product.Price;
        existing.Stock = product.Stock;
        existing.ImageUrl = product.ImageUrl;
        existing.Status = product.Status;
        existing.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return existing;
    }

    public async Task<bool> DeleteProductAsync(Guid affiliateId, Guid id)
    {
        var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id && p.AffiliateId == affiliateId);
        if (product == null) return false;
        _context.Products.Remove(product);
        await _context.SaveChangesAsync();
        return true;
    }
}

public class InvoiceService : IInvoiceService
{
    private readonly AppDbContext _context;
    private readonly IInvoiceNotificationService _notifications;
    private readonly IAuditLogService _audit;

    public InvoiceService(AppDbContext context, IInvoiceNotificationService notifications, IAuditLogService audit)
    {
        _context = context;
        _notifications = notifications;
        _audit = audit;
    }

    public async Task<PaginatedResponse<Invoice>> GetInvoicesAsync(Guid affiliateId, string? status = null, DateTime? dateFrom = null, DateTime? dateTo = null)
    {
        var baseQuery = _context.Invoices.Where(i => i.AffiliateId == affiliateId);
        
        IQueryable<Invoice> query = baseQuery.Include(i => i.Customer).Include(i => i.Items);

        if (!string.IsNullOrEmpty(status)) query = query.Where(i => i.Status == status);
        if (dateFrom.HasValue) query = query.Where(i => i.IssueDate >= dateFrom.Value);
        if (dateTo.HasValue) query = query.Where(i => i.IssueDate <= dateTo.Value);
        
        var total = await query.CountAsync();
        var data = await query.OrderByDescending(i => i.IssueDate).ToListAsync();
        return new PaginatedResponse<Invoice> { Data = data, Total = total, Page = 1, TotalPages = 1 };
    }

    public async Task<Invoice?> GetInvoiceAsync(Guid affiliateId, Guid id)
        => await _context.Invoices.Include(i => i.Customer).Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);

    public async Task<Invoice> CreateInvoiceAsync(Guid affiliateId, Invoice invoice, List<InvoiceItem>? items = null, Guid? replacesInvoiceId = null, string? actorId = null, string? actorName = null)
    {
        invoice.AffiliateId = affiliateId;
        invoice.Id = Guid.NewGuid();
        invoice.InvoiceNumber = $"INV-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString()[..8]}";
        invoice.IssueDate = invoice.IssueDate == default ? DateTime.UtcNow : invoice.IssueDate;
        invoice.CreatedAt = DateTime.UtcNow;

        // Mismo motivo de siempre (Appointment.Date, TableReservation.Date, Proposal.ExpiresAt): el
        // <input type="date"> del front manda una fecha "bare" (sin hora/zona) que deserializa con
        // DateTimeKind.Unspecified, y la columna es timestamptz -- Npgsql rechaza escribir ahí un
        // DateTime Unspecified y el guardado fallaba en silencio cada vez que se ponía vencimiento.
        if (invoice.DueDate.HasValue)
            invoice.DueDate = DateTime.SpecifyKind(invoice.DueDate.Value, DateTimeKind.Utc);
        if (invoice.PaidDate.HasValue)
            invoice.PaidDate = DateTime.SpecifyKind(invoice.PaidDate.Value, DateTimeKind.Utc);

        // Las líneas llegan sueltas (sin InvoiceId todavía, el cliente no lo conoce hasta que
        // se crea la factura) — el total nunca se confía al request, se recalcula acá para que
        // no se pueda mandar un Total arbitrario que no cuadre con las líneas reales.
        if (items is { Count: > 0 })
        {
            invoice.Items = items.Select(i => new InvoiceItem
            {
                Id = Guid.NewGuid(),
                Description = i.Description,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                Total = i.Quantity * i.UnitPrice,
            }).ToList();
            invoice.Subtotal = invoice.Items.Sum(i => i.Total);
            invoice.Total = invoice.Subtotal + invoice.Tax;
        }

        // Factura de corrección — enlazada en ambos sentidos a la que reemplaza, sin tocar el
        // documento original (ver VoidInvoiceAsync). replacesInvoiceId ya viene validado (mismo
        // afiliado) desde el endpoint.
        Invoice? replaced = null;
        if (replacesInvoiceId.HasValue)
        {
            replaced = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == replacesInvoiceId.Value && i.AffiliateId == affiliateId);
            if (replaced != null)
                invoice.ReplacesInvoiceId = replaced.Id;
        }

        _context.Invoices.Add(invoice);
        if (replaced != null)
            replaced.ReplacedByInvoiceId = invoice.Id;
        await _context.SaveChangesAsync();

        await _audit.LogAsync(affiliateId, "invoice.created", "Invoice", invoice.Id,
            $"Factura {invoice.InvoiceNumber} creada por {invoice.Total:C}" + (replaced != null ? $" (corrige {replaced.InvoiceNumber})" : ""),
            actorId, actorName);

        return invoice;
    }

    public async Task<Invoice?> UpdateInvoiceAsync(Guid affiliateId, Guid id, Invoice invoice, List<InvoiceItem>? items = null, string? actorId = null, string? actorName = null)
    {
        var existing = await _context.Invoices.Include(i => i.Items).Include(i => i.Customer).Include(i => i.Affiliate).FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);
        if (existing == null) return null;

        // Editar de verdad (cliente/líneas/vencimiento) solo mientras sigue Pending/Overdue —
        // una vez Paid o Cancelled es un documento financiero cerrado (ver VoidInvoiceAsync para
        // "corregir" una ya pagada/anulada con una factura de corrección enlazada). Esto es
        // aparte del cambio de estado (Mark paid / Mark preparing), que sigue pasando por este
        // mismo método pero sin mandar Items — ver UpdateInvoiceRequest en el endpoint.
        if (items is { Count: > 0 } && existing.Status != "Pending" && existing.Status != "Overdue")
            throw new InvalidOperationException(
                "Esta factura ya no se puede editar — solo mientras está pendiente. Anúlala y crea una factura de corrección si hace falta cambiar algo.");

        var wasPaid = existing.Status == "Paid";
        existing.CustomerId = invoice.CustomerId;
        existing.Tax = invoice.Tax;
        existing.Status = invoice.Status;
        existing.DueDate = invoice.DueDate.HasValue ? DateTime.SpecifyKind(invoice.DueDate.Value, DateTimeKind.Utc) : null;
        existing.PaidDate = invoice.PaidDate.HasValue ? DateTime.SpecifyKind(invoice.PaidDate.Value, DateTimeKind.Utc) : null;
        existing.Notes = invoice.Notes;
        existing.UpdatedAt = DateTime.UtcNow;

        if (items is { Count: > 0 })
        {
            // Igual criterio que CreateInvoiceAsync: el total nunca se confía al request, se
            // recalcula acá a partir de las líneas reales.
            // AddRange explícito: las líneas nuevas ya traen Id y, puestas solo en existing.Items, EF las tomaría por
            // existentes (UPDATE de 0 filas → DbUpdateConcurrencyException).
            _context.InvoiceItems.RemoveRange(existing.Items);
            var newItems = items.Select(i => new InvoiceItem
            {
                Id = Guid.NewGuid(),
                InvoiceId = existing.Id,
                Description = i.Description,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                Total = i.Quantity * i.UnitPrice,
            }).ToList();
            _context.InvoiceItems.AddRange(newItems); // EF las agrega también a existing.Items
            existing.Subtotal = newItems.Sum(i => i.Total);
            existing.Total = existing.Subtotal + existing.Tax;
        }
        else
        {
            existing.Subtotal = invoice.Subtotal;
            existing.Total = invoice.Total;
        }

        await _context.SaveChangesAsync();

        if (!wasPaid && existing.Status == "Paid")
        {
            await _audit.LogAsync(affiliateId, "invoice.paid", "Invoice", existing.Id,
                $"Factura {existing.InvoiceNumber} marcada como pagada ({existing.Total:C})", actorId, actorName);
            if (existing.Customer is not null)
            {
                var currency = string.IsNullOrWhiteSpace(existing.Affiliate?.Currency) ? "USD" : existing.Affiliate!.Currency.ToUpperInvariant();
                await _notifications.NotifyInvoicePaidAsync(existing, existing.Customer, existing.Affiliate?.Name ?? "", currency);
            }
        }
        else if (items is { Count: > 0 })
            await _audit.LogAsync(affiliateId, "invoice.edited", "Invoice", existing.Id,
                $"Factura {existing.InvoiceNumber} editada (cliente/líneas/vencimiento) — nuevo total {existing.Total:C}", actorId, actorName);

        return existing;
    }

    public async Task<bool> DeleteInvoiceAsync(Guid affiliateId, Guid id)
    {
        var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);
        if (invoice == null) return false;
        // Antes borraba cualquier factura sin importar su estado — el endpoint nunca estaba
        // expuesto en el frontend, pero la ruta cruda no tenía ninguna guardia. Ahora solo
        // Pending/Overdue, nunca una ya cobrada o anulada; para eso está el borrado real desde
        // /ops (solo Owner), aparte — ver PlatformAdminService.DeleteInvoiceHardAsync.
        if (invoice.Status != "Pending" && invoice.Status != "Overdue")
            throw new InvalidOperationException("Solo se pueden borrar facturas pendientes. Esta ya está pagada o anulada.");
        _context.Invoices.Remove(invoice);
        await _context.SaveChangesAsync();
        return true;
    }

    // Anular en vez de editar/borrar — Invoice es un documento financiero, el original queda
    // intacto para efectos fiscales. Para "corregir" algo, el dueño anula esta y crea una nueva
    // factura pasando replacesInvoiceId (ver CreateInvoiceAsync), que queda enlazada en ambos
    // sentidos con ReplacesInvoiceId/ReplacedByInvoiceId.
    public async Task<Invoice?> VoidInvoiceAsync(Guid affiliateId, Guid id, string reason, string? actorId = null, string? actorName = null)
    {
        var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.AffiliateId == affiliateId);
        if (invoice == null) return null;
        if (invoice.Status == "Cancelled")
            throw new InvalidOperationException("Esta factura ya está anulada.");

        invoice.Status = "Cancelled";
        invoice.VoidedAt = DateTime.UtcNow;
        invoice.VoidReason = reason;
        invoice.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        await _audit.LogAsync(affiliateId, "invoice.voided", "Invoice", invoice.Id,
            $"Factura {invoice.InvoiceNumber} anulada: {reason}", actorId, actorName);

        return invoice;
    }

    // Mismo patrón que OrderService.CreatePosCheckoutAsync: Checkout Session en modo "payment",
    // ejecutada con el header Stripe-Account de la cuenta conectada del afiliado (direct charge —
    // el dinero entra directo a la cuenta del afiliado, MaalCa nunca la toca). Las líneas salen de
    // Invoice.Items (ya recalculados y persistidos en CreateInvoiceAsync), nunca de un total suelto
    // que mande el cliente.
    public async Task<string?> CreateInvoiceCheckoutAsync(Guid affiliateId, Guid invoiceId, string successUrl, string cancelUrl, string? actorId = null, string? actorName = null)
    {
        var invoice = await _context.Invoices
            .Include(i => i.Affiliate)
            .Include(i => i.Customer)
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.AffiliateId == affiliateId);
        if (invoice is null || invoice.Affiliate is null) return null;

        var affiliate = invoice.Affiliate;
        if (!affiliate.StripeConnectChargesEnabled || string.IsNullOrEmpty(affiliate.StripeConnectAccountId))
            throw new InvalidOperationException("Conecta Stripe en Configuración antes de cobrar esta factura.");

        var currency = string.IsNullOrWhiteSpace(affiliate.Currency) ? "USD" : affiliate.Currency.ToUpperInvariant();

        Stripe.StripeConfiguration.ApiKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY") ?? "";
        var requestOptions = new Stripe.RequestOptions { StripeAccount = affiliate.StripeConnectAccountId };

        List<Stripe.Checkout.SessionLineItemOptions> lineItems;
        if (invoice.Items is { Count: > 0 })
        {
            lineItems = invoice.Items.Select(i => new Stripe.Checkout.SessionLineItemOptions
            {
                Quantity = i.Quantity,
                PriceData = new Stripe.Checkout.SessionLineItemPriceDataOptions
                {
                    Currency = currency.ToLowerInvariant(),
                    UnitAmount = (long)Math.Round(i.UnitPrice * 100),
                    ProductData = new Stripe.Checkout.SessionLineItemPriceDataProductDataOptions { Name = i.Description },
                },
            }).ToList();

            if (invoice.Tax > 0)
            {
                lineItems.Add(new Stripe.Checkout.SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new Stripe.Checkout.SessionLineItemPriceDataOptions
                    {
                        Currency = currency.ToLowerInvariant(),
                        UnitAmount = (long)Math.Round(invoice.Tax * 100),
                        ProductData = new Stripe.Checkout.SessionLineItemPriceDataProductDataOptions { Name = "Tax" },
                    },
                });
            }
        }
        else
        {
            // Factura sin líneas detalladas (dato viejo o editada a mano) — un solo renglón con el
            // Total ya calculado, para no dejar el cobro sin poder generarse.
            lineItems = new List<Stripe.Checkout.SessionLineItemOptions>
            {
                new Stripe.Checkout.SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new Stripe.Checkout.SessionLineItemPriceDataOptions
                    {
                        Currency = currency.ToLowerInvariant(),
                        UnitAmount = (long)Math.Round(invoice.Total * 100),
                        ProductData = new Stripe.Checkout.SessionLineItemPriceDataProductDataOptions { Name = $"Factura {invoice.InvoiceNumber}" },
                    },
                },
            };
        }

        var session = await new Stripe.Checkout.SessionService().CreateAsync(new Stripe.Checkout.SessionCreateOptions
        {
            Mode = "payment",
            LineItems = lineItems,
            SuccessUrl = successUrl,
            CancelUrl = cancelUrl,
            ClientReferenceId = invoice.Id.ToString(),
        }, requestOptions);

        invoice.StripeCheckoutSessionId = session.Id;
        invoice.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        if (invoice.Customer is not null)
            await _notifications.NotifyInvoicePaymentLinkAsync(invoice, invoice.Customer, affiliate.Name, currency, session.Url);

        await _audit.LogAsync(affiliateId, "invoice.checkout_link_created", "Invoice", invoice.Id,
            $"Link de cobro generado para {invoice.InvoiceNumber}", actorId, actorName);

        return session.Url;
    }

    public async Task ConfirmFromWebhookAsync(string checkoutSessionId, string? paymentIntentId)
    {
        // Busca por StripeCheckoutSessionId, no por Id de factura — el webhook solo trae el id de
        // la Session de Stripe (ver StripeConnectService.HandleWebhookEventAsync).
        var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.StripeCheckoutSessionId == checkoutSessionId);
        // Solo actúa si sigue pendiente de cobro — evita pisar un "Marcar pagada" manual ya
        // aplicado, o reprocesar una factura ya cancelada.
        if (invoice is null || (invoice.Status != "Pending" && invoice.Status != "Overdue")) return;

        invoice.Status = "Paid";
        invoice.PaidDate = DateTime.UtcNow;
        invoice.StripePaymentIntentId = paymentIntentId;
        invoice.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        // Sin actorId/actorName acá — el webhook lo dispara Stripe, no un usuario logueado.
        await _audit.LogAsync(invoice.AffiliateId, "invoice.paid", "Invoice", invoice.Id,
            $"Factura {invoice.InvoiceNumber} pagada por Stripe ({invoice.Total:C})", null, "Stripe (webhook)");
    }
}

public class AuditLogService : IAuditLogService
{
    private readonly AppDbContext _context;

    public AuditLogService(AppDbContext context)
    {
        _context = context;
    }

    public async Task LogAsync(Guid? affiliateId, string action, string entityType, Guid? entityId, string description, string? actorId = null, string? actorName = null, object? metadata = null)
    {
        try
        {
            _context.AuditLogEntries.Add(new AuditLogEntry
            {
                AffiliateId = affiliateId,
                ActorId = actorId,
                ActorName = actorName,
                Action = action,
                EntityType = entityType,
                EntityId = entityId,
                Description = description,
                MetadataJson = metadata != null ? System.Text.Json.JsonSerializer.Serialize(metadata) : null,
            });
            await _context.SaveChangesAsync();
        }
        catch
        {
            // El audit log nunca debe tumbar la operación real que dispara el log — se traga
            // el error. Si Postgres está caído, ya hay problemas mayores que este log perdido.
        }
    }

    public async Task<PaginatedResponse<AuditLogEntry>> GetLogsAsync(Guid affiliateId, string? entityType = null, Guid? entityId = null, int page = 1, int pageSize = 50)
    {
        var query = _context.AuditLogEntries.Where(a => a.AffiliateId == affiliateId);
        if (!string.IsNullOrEmpty(entityType)) query = query.Where(a => a.EntityType == entityType);
        if (entityId.HasValue) query = query.Where(a => a.EntityId == entityId.Value);

        var total = await query.CountAsync();
        var data = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PaginatedResponse<AuditLogEntry>
        {
            Data = data,
            Total = total,
            Page = page,
            TotalPages = (int)Math.Ceiling(total / (double)pageSize),
        };
    }
}

public class MetricsService : IMetricsService
{
    private readonly AppDbContext _context;

    public MetricsService(AppDbContext context) => _context = context;

    public async Task<object> GetMetricsAsync(Guid affiliateId)
    {
        var revenue = await _context.Invoices.Where(i => i.AffiliateId == affiliateId && i.Status == "Paid").SumAsync(i => i.Total);
        var appointments = await _context.Appointments.CountAsync(a => a.AffiliateId == affiliateId);
        var customers = await _context.Customers.CountAsync(c => c.AffiliateId == affiliateId);
        var inventoryValue = await _context.InventoryItems.Where(i => i.AffiliateId == affiliateId).SumAsync(i => i.Quantity * i.UnitPrice);
        var queueLength = await _context.QueueEntries.CountAsync(q => q.AffiliateId == affiliateId && q.Status == "waiting");

        return new { revenue, appointments, customers, inventoryValue, queueLength };
    }
}

public class LeadService : ILeadService
{
    private readonly AppDbContext _context;

    public LeadService(AppDbContext context) => _context = context;

    public async Task<object> GetOverviewMetricsAsync()
    {
        var activeProjects = await _context.Affiliates.CountAsync(a => a.IsActive);
        var collaborators = await _context.TeamMembers.CountAsync();
        var customers = await _context.Customers.CountAsync();
        return new { activeProjects, collaborators, customers, yearsExperience = 5 };
    }

    public async Task<Lead> CreatePropertyLeadAsync(Lead lead)
    {
        lead.Id = Guid.NewGuid();
        lead.Source = "properties";
        lead.CreatedAt = DateTime.UtcNow;
        _context.Leads.Add(lead);
        await _context.SaveChangesAsync();
        return lead;
    }

    public async Task<Lead> CreateCirisonicLeadAsync(Lead lead)
    {
        lead.Id = Guid.NewGuid();
        lead.Source = "cirisonic";
        lead.CreatedAt = DateTime.UtcNow;
        _context.Leads.Add(lead);
        await _context.SaveChangesAsync();
        return lead;
    }
}
