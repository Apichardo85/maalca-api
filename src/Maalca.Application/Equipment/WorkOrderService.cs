using System.Text.Json;
using Maalca.Application.Inventory;
using Maalca.Application.Quality;
using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Equipment;

public record WorkOrderPartDto(Guid Id, Guid InventoryItemId, string ItemName, Guid? InventoryLotId, string? LotNumber, decimal Quantity, string? Notes);
/// <summary>Sin precios a propósito: el técnico la ve completa.</summary>
public record WorkOrderDto(Guid Id, string Type, string Status, string? Title, string? Description,
    Guid? AssetId, string? AssetLabel, Guid? CustomerId, string? CustomerName,
    Guid? CustomerSiteId, string? SiteName, string? SiteAddress, decimal? GpsLat, decimal? GpsLng, string? ContactName, string? ContactPhone,
    Guid? AssignedTeamMemberId, string? AssignedName, Guid? DoneByTeamMemberId, string? DoneByName,
    DateOnly? ScheduledFor, DateTime? StartedAt, DateTime? DoneAt, DateTime? CanceledAt, string? CancelReason, bool AssetDown,
    Guid? QualityPlanId, string? QualityPlanName, IReadOnlyList<QualityParameterDto> Parameters,
    string? SignedByName, string? SignatureUrl, IReadOnlyList<string> Photos, string? ResolutionNotes,
    IReadOnlyList<WorkOrderPartDto> Parts, Guid? InspectionId, string? InspectionResult, bool IsDemo, DateTime CreatedAt);

public record CreateWorkOrderRequest(string Type, Guid? AssetId = null, Guid? CustomerId = null, Guid? CustomerSiteId = null,
    string? Title = null, string? Description = null, DateOnly? ScheduledFor = null, Guid? AssignedTeamMemberId = null,
    bool AssetDown = false, Guid? QualityPlanId = null);
/// <summary>PATCH: solo cambia lo que viene; Clear* vacía.</summary>
public record UpdateWorkOrderRequest(Guid? AssignedTeamMemberId = null, bool ClearAssigned = false,
    DateOnly? ScheduledFor = null, bool ClearScheduled = false, string? Title = null, string? Description = null,
    bool? AssetDown = null, Guid? QualityPlanId = null, bool ClearQualityPlan = false, Guid? CustomerSiteId = null);
public record WorkOrderPartInput(Guid InventoryItemId, decimal Quantity, Guid? InventoryLotId = null, string? Notes = null);
/// <summary>
/// Terminar: lecturas (si la orden tiene plan), piezas usadas, firma (nombre e imagen https), fotos https y notas.
/// AssetWorking = false en un correctivo deja el equipo fuera de uso.
/// </summary>
public record CompleteWorkOrderRequest(IReadOnlyList<QualityReadingInput>? Readings = null, bool HasObservations = false,
    IReadOnlyList<WorkOrderPartInput>? Parts = null, string? SignedByName = null, string? SignatureUrl = null,
    IReadOnlyList<string>? Photos = null, string? ResolutionNotes = null, bool? AssetWorking = null, Guid? DoneByTeamMemberId = null);
public record CancelWorkOrderRequest(string? Reason = null);
public record PartCatalogItemDto(Guid Id, string Name, string? Category, string TrackingMode, decimal Quantity);
public record EquipmentSettingsDto(int PreventiveLeadDays);

/// <summary>
/// Órdenes de servicio (plan "Equipos en venta y renta", fase E3). techId = el miembro del equipo que pide, cuando es un
/// técnico (perfil technician): solo ve y trabaja sus órdenes asignadas. Las piezas salen por StockLedger con la llave
/// de la orden (FEFO en lotes); las lecturas crean una inspección de Calidad con la llave de la orden.
/// </summary>
public class WorkOrderService(AppDbContext db)
{
    public const int MaxPhotos = 10;

    // ── Lectura ──────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<WorkOrderDto>> ListAsync(Guid affiliateId, string? status = null, string? type = null,
        Guid? assignedTo = null, Guid? assetId = null, Guid? customerId = null, bool openOnly = false, int take = 200)
    {
        var q = Query().Where(w => w.AffiliateId == affiliateId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(w => w.Status == status);
        if (openOnly) q = q.Where(w => w.Status == WorkOrderStatuses.Unassigned || w.Status == WorkOrderStatuses.Assigned || w.Status == WorkOrderStatuses.InProgress);
        if (!string.IsNullOrWhiteSpace(type)) q = q.Where(w => w.Type == type);
        if (assignedTo is { } t) q = q.Where(w => w.AssignedTeamMemberId == t);
        if (assetId is { } a) q = q.Where(w => w.AssetId == a);
        if (customerId is { } c) q = q.Where(w => w.CustomerId == c);
        var rows = await q.OrderBy(w => w.ScheduledFor == null).ThenBy(w => w.ScheduledFor).ThenByDescending(w => w.CreatedAt)
            .Take(Math.Clamp(take, 1, 500)).ToListAsync();
        return await ToDtosAsync(rows);
    }

    /// <summary>Mis órdenes (técnico): las abiertas asignadas a él, por fecha.</summary>
    public Task<IReadOnlyList<WorkOrderDto>> ListMineAsync(Guid affiliateId, Guid teamMemberId) =>
        ListAsync(affiliateId, assignedTo: teamMemberId, openOnly: true);

    public async Task<WorkOrderDto?> GetAsync(Guid affiliateId, Guid workOrderId, Guid? techId = null)
    {
        var w = await Query().FirstOrDefaultAsync(x => x.Id == workOrderId && x.AffiliateId == affiliateId);
        if (w is null || (techId is not null && w.AssignedTeamMemberId != techId)) return null;
        return (await ToDtosAsync(new[] { w }))[0];
    }

    /// <summary>Productos para elegir piezas: nombre y existencia, sin precios.</summary>
    public async Task<IReadOnlyList<PartCatalogItemDto>> PartsCatalogAsync(Guid affiliateId, string? q = null)
    {
        var items = db.InventoryItems.AsNoTracking().Where(i => i.AffiliateId == affiliateId && i.Status == "Active");
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = $"%{q.Trim()}%";
            items = items.Where(i => EF.Functions.ILike(i.Name, term) || (i.Category != null && EF.Functions.ILike(i.Category, term)));
        }
        return await items.OrderBy(i => i.Name).Take(200)
            .Select(i => new PartCatalogItemDto(i.Id, i.Name, i.Category, i.TrackingMode, i.Quantity)).ToListAsync();
    }

    // ── Escritura ────────────────────────────────────────────────────────────

    public async Task<WorkOrderDto> CreateAsync(Guid affiliateId, CreateWorkOrderRequest r, string? actor)
    {
        var type = r.Type?.Trim().ToLowerInvariant();
        if (!WorkOrderTypes.IsValid(type)) throw new InventoryRuleException("Tipo inválido: installation, preventive, corrective, inspection o removal.");
        var w = new WorkOrder { AffiliateId = affiliateId, Type = type!, CreatedBy = Cut(actor, 100), AssetDown = type == WorkOrderTypes.Corrective && r.AssetDown };

        Asset? asset = null;
        if (r.AssetId is { } assetId)
        {
            asset = await db.Assets.AsNoTracking().Include(a => a.InventoryItem).FirstOrDefaultAsync(a => a.Id == assetId && a.AffiliateId == affiliateId)
                ?? throw new InventoryRuleException("Equipo no encontrado.");
            w.AssetId = asset.Id;
        }
        else if (type is WorkOrderTypes.Preventive or WorkOrderTypes.Installation)
            throw new InventoryRuleException("Una instalación o un preventivo es sobre un equipo.");

        w.CustomerId = r.CustomerId ?? asset?.CustomerId;
        if (w.CustomerId is { } cid && !await db.Customers.AnyAsync(c => c.Id == cid && c.AffiliateId == affiliateId))
            throw new InventoryRuleException("Cliente no encontrado.");
        w.CustomerSiteId = await SiteAsync(affiliateId, w.CustomerId, r.CustomerSiteId ?? (asset?.CustomerId == w.CustomerId ? asset?.CustomerSiteId : null));
        w.Title = Cut(r.Title, 200) ?? DefaultTitle(type!, asset);
        w.Description = Cut(r.Description, 2000);
        w.ScheduledFor = r.ScheduledFor;
        w.QualityPlanId = await PlanAsync(affiliateId, r.QualityPlanId)
            ?? (type is WorkOrderTypes.Preventive or WorkOrderTypes.Inspection && asset is not null ? await EffectivePlanAsync(asset) : null);
        await AssignAsync(affiliateId, w, r.AssignedTeamMemberId);
        if (w.AssetId is { } aid2 && type is WorkOrderTypes.Preventive or WorkOrderTypes.Installation
            && await db.WorkOrders.AnyAsync(x => x.AssetId == aid2 && x.Type == type
                && (x.Status == WorkOrderStatuses.Unassigned || x.Status == WorkOrderStatuses.Assigned || x.Status == WorkOrderStatuses.InProgress)))
            throw new InventoryRuleException("Este equipo ya tiene una orden de ese tipo abierta.");

        db.WorkOrders.Add(w);
        await db.SaveChangesAsync();
        return (await GetAsync(affiliateId, w.Id))!;
    }

    public async Task<WorkOrderDto?> UpdateAsync(Guid affiliateId, Guid workOrderId, UpdateWorkOrderRequest r, string? actor)
    {
        var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == workOrderId && x.AffiliateId == affiliateId);
        if (w is null) return null;
        if (!WorkOrderStatuses.IsOpen(w.Status)) throw new InventoryRuleException("La orden ya está cerrada.");
        if (r.ClearAssigned) await AssignAsync(affiliateId, w, null);
        else if (r.AssignedTeamMemberId is { } tid) await AssignAsync(affiliateId, w, tid);
        if (r.ClearScheduled) w.ScheduledFor = null;
        else if (r.ScheduledFor is { } d) w.ScheduledFor = d;
        if (r.Title is not null) w.Title = Cut(r.Title, 200) ?? w.Title;
        if (r.Description is not null) w.Description = Cut(r.Description, 2000);
        if (r.AssetDown is { } down) w.AssetDown = w.Type == WorkOrderTypes.Corrective && down;
        if (r.ClearQualityPlan) w.QualityPlanId = null;
        else if (r.QualityPlanId is { } pid) w.QualityPlanId = await PlanAsync(affiliateId, pid);
        if (r.CustomerSiteId is { } sid) w.CustomerSiteId = await SiteAsync(affiliateId, w.CustomerId, sid);
        w.UpdatedAt = DateTime.UtcNow;
        w.UpdatedBy = Cut(actor, 100);
        await db.SaveChangesAsync();
        return await GetAsync(affiliateId, workOrderId);
    }

    public async Task<WorkOrderDto?> StartAsync(Guid affiliateId, Guid workOrderId, Guid? techId, string? actor)
    {
        var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == workOrderId && x.AffiliateId == affiliateId);
        if (w is null || (techId is not null && w.AssignedTeamMemberId != techId)) return null;
        if (!WorkOrderStatuses.IsOpen(w.Status)) throw new InventoryRuleException("La orden ya está cerrada.");
        if (w.AssignedTeamMemberId is null && techId is null) throw new InventoryRuleException("Asigna un técnico antes de empezar.");
        w.Status = WorkOrderStatuses.InProgress;
        w.StartedAt ??= DateTime.UtcNow;
        w.UpdatedAt = DateTime.UtcNow;
        w.UpdatedBy = Cut(actor, 100);
        await db.SaveChangesAsync();
        return await GetAsync(affiliateId, workOrderId);
    }

    public async Task<WorkOrderDto?> CancelAsync(Guid affiliateId, Guid workOrderId, CancelWorkOrderRequest r, string? actor)
    {
        var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == workOrderId && x.AffiliateId == affiliateId);
        if (w is null) return null;
        if (!WorkOrderStatuses.IsOpen(w.Status)) throw new InventoryRuleException("La orden ya está cerrada.");
        w.Status = WorkOrderStatuses.Canceled;
        w.CanceledAt = DateTime.UtcNow;
        w.CancelReason = Cut(r.Reason, 300);
        w.UpdatedAt = DateTime.UtcNow;
        w.UpdatedBy = Cut(actor, 100);
        await CloseRouteStopsAsync(w.Id, "skipped", "Orden de servicio cancelada");
        await db.SaveChangesAsync();
        return await GetAsync(affiliateId, workOrderId);
    }

    /// <summary>
    /// Termina la orden en una sola transacción: piezas (rechaza si no alcanza), inspección con lecturas si la orden tiene
    /// plan, cambios al equipo (instalado, sede, fuera de uso) y bitácora. Si algo falla no queda nada a medias.
    /// </summary>
    public async Task<WorkOrderDto?> CompleteAsync(Guid affiliateId, Guid workOrderId, CompleteWorkOrderRequest r, Guid? techId, string? actor)
    {
        var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == workOrderId && x.AffiliateId == affiliateId);
        if (w is null || (techId is not null && w.AssignedTeamMemberId != techId)) return null;
        if (!WorkOrderStatuses.IsOpen(w.Status)) throw new InventoryRuleException("La orden ya está cerrada.");

        var signature = Https(r.SignatureUrl, "La firma");
        var photos = (r.Photos ?? Array.Empty<string>()).Select(p => Https(p, "Cada foto")!).Where(p => p is not null).ToList();
        if (photos.Count > MaxPhotos) throw new InventoryRuleException($"Hasta {MaxPhotos} fotos por orden.");
        if (signature is not null && string.IsNullOrWhiteSpace(r.SignedByName)) throw new InventoryRuleException("Escribe el nombre de quien firma.");
        var doneBy = r.DoneByTeamMemberId ?? techId ?? w.AssignedTeamMemberId;
        if (doneBy is { } d && !await db.TeamMembers.AnyAsync(t => t.Id == d && t.AffiliateId == affiliateId))
            throw new InventoryRuleException("Miembro del equipo no encontrado.");
        if (w.QualityPlanId is null && r.Readings is { Count: > 0 }) throw new InventoryRuleException("Esta orden no tiene plan de Calidad: no lleva lecturas.");

        var timezone = await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId).Select(a => a.Timezone).FirstOrDefaultAsync();
        var today = StockLedger.Today(timezone);
        await using var stock = await StockLedger.BeginAsync(db);
        try
        {
            foreach (var input in r.Parts ?? Array.Empty<WorkOrderPartInput>())
                await IssuePartAsync(affiliateId, w, input);

            string? inspectionResult = null;
            if (w.QualityPlanId is { } planId)
                inspectionResult = (await new QualityService(db).CreateInspectionAsync(affiliateId, new CreateQualityInspectionRequest(today, planId, AssetId: w.AssetId,
                    Readings: r.Readings, HasObservations: r.HasObservations, Notes: Cut(r.ResolutionNotes, 2000), DoneByTeamMemberId: doneBy), actor, w.Id)).Result;

            if (w.AssetId is { } assetId)
            {
                var asset = await db.Assets.FirstAsync(a => a.Id == assetId);
                if (w.Type == WorkOrderTypes.Installation && asset.InstalledAt is null)
                {
                    asset.InstalledAt = today;
                    AddEvent(asset, AssetEventTypes.Installed, actor, $"Instalado el {today:dd/MM/yyyy}", null);
                }
                if (w.CustomerSiteId is not null && asset.CustomerSiteId is null && asset.CustomerId == w.CustomerId)
                    asset.CustomerSiteId = w.CustomerSiteId;
                if (w.Type == WorkOrderTypes.Corrective && r.AssetWorking == false) asset.HealthOverride = AssetHealthStates.OutOfService;
                if (w.Type == WorkOrderTypes.Corrective && r.AssetWorking == true && asset.HealthOverride == AssetHealthStates.OutOfService)
                    asset.HealthOverride = null;
                asset.UpdatedAt = DateTime.UtcNow;
                AddEvent(asset, AssetEventTypes.Serviced, actor, Cut($"{TypeLabel(w.Type)}{(r.ResolutionNotes is { Length: > 0 } n ? $": {n}" : "")}", 1000), w.Id);
                // Retiro de una renta: el equipo vuelve a bodega; si su inspección no cumple, queda fuera de uso (E4).
                if (w.Type == WorkOrderTypes.Removal && w.AssetRentalId is { } rentalId)
                    await new RentalService(db).ReceiveFromRemovalAsync(rentalId, inspectionResult == QualityResults.Fail);
            }

            w.Status = WorkOrderStatuses.Done;
            w.DoneAt = DateTime.UtcNow;
            w.StartedAt ??= w.DoneAt;
            w.DoneByTeamMemberId = doneBy;
            w.SignedByName = Cut(r.SignedByName, 120);
            w.SignatureUrl = signature;
            w.PhotosJson = photos.Count > 0 ? JsonSerializer.Serialize(photos) : null;
            w.ResolutionNotes = Cut(r.ResolutionNotes, 2000);
            w.UpdatedAt = DateTime.UtcNow;
            w.UpdatedBy = Cut(actor, 100);
            await CloseRouteStopsAsync(w.Id, "visited", null);
            await db.SaveChangesAsync();
            await stock.CommitAsync();
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
        return await GetAsync(affiliateId, workOrderId);
    }

    private async Task IssuePartAsync(Guid affiliateId, WorkOrder w, WorkOrderPartInput input)
    {
        if (input.Quantity <= 0) throw new InventoryRuleException("La cantidad de cada pieza debe ser mayor que 0.");
        var item = (await db.InventoryItems
            .FromSqlInterpolated($@"SELECT * FROM ""InventoryItems"" WHERE ""Id"" = {input.InventoryItemId} AND ""AffiliateId"" = {affiliateId} FOR UPDATE")
            .ToListAsync()).FirstOrDefault() ?? throw new InventoryRuleException("Pieza no encontrada.");
        if (item.TrackingMode == InventoryTrackingModes.Serial && input.Quantity != Math.Floor(input.Quantity))
            throw new InventoryRuleException($"\"{item.Name}\" va por serie: la cantidad es entera.");
        if (input.InventoryLotId is { } lotId && !await db.InventoryLots.AnyAsync(l => l.Id == lotId && l.InventoryItemId == item.Id))
            throw new InventoryRuleException($"El lote no es de \"{item.Name}\".");

        if (item.TrackStock)
        {
            var result = await StockLedger.IssueAsync(db, item, input.Quantity, StockSource.WorkOrder(w.Id, w.CustomerId),
                $"Orden de servicio: {w.Title}", StockShortage.DeductAvailable, preferredLotId: input.InventoryLotId);
            if (result.Shortage > 0) throw new InventoryRuleException($"No hay suficiente \"{item.Name}\": faltan {result.Shortage:0.###}.");
        }
        db.WorkOrderParts.Add(new WorkOrderPart
        {
            WorkOrderId = w.Id, InventoryItemId = item.Id, InventoryLotId = input.InventoryLotId, Quantity = input.Quantity, Notes = Cut(input.Notes, 300),
        });
    }

    // ── Ajustes ──────────────────────────────────────────────────────────────

    public async Task<EquipmentSettingsDto?> GetSettingsAsync(Guid affiliateId) =>
        await db.Affiliates.AsNoTracking().Where(a => a.Id == affiliateId)
            .Select(a => new EquipmentSettingsDto(a.EquipmentPreventiveLeadDays)).FirstOrDefaultAsync();

    public async Task<EquipmentSettingsDto?> UpdateSettingsAsync(Guid affiliateId, EquipmentSettingsDto r)
    {
        if (r.PreventiveLeadDays is < 0 or > 365) throw new InventoryRuleException("Los días de anticipación van de 0 a 365.");
        var a = await db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        a.EquipmentPreventiveLeadDays = r.PreventiveLeadDays;
        await db.SaveChangesAsync();
        return new EquipmentSettingsDto(a.EquipmentPreventiveLeadDays);
    }

    // ── Apoyo ────────────────────────────────────────────────────────────────

    private async Task AssignAsync(Guid affiliateId, WorkOrder w, Guid? teamMemberId)
    {
        if (teamMemberId is { } tid && !await db.TeamMembers.AnyAsync(t => t.Id == tid && t.AffiliateId == affiliateId && t.IsActive))
            throw new InventoryRuleException("Técnico no encontrado o inactivo.");
        w.AssignedTeamMemberId = teamMemberId;
        if (w.Status != WorkOrderStatuses.InProgress)
            w.Status = teamMemberId is null ? WorkOrderStatuses.Unassigned : WorkOrderStatuses.Assigned;
    }

    private async Task<Guid?> SiteAsync(Guid affiliateId, Guid? customerId, Guid? siteId)
    {
        if (siteId is not { } sid) return null;
        var site = await db.CustomerSites.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && s.AffiliateId == affiliateId)
            ?? throw new InventoryRuleException("Sede no encontrada.");
        if (site.CustomerId != customerId) throw new InventoryRuleException("La sede es de otro cliente.");
        return sid;
    }

    private async Task<Guid?> PlanAsync(Guid affiliateId, Guid? planId)
    {
        if (planId is not { } pid) return null;
        if (!await db.QualityPlans.AnyAsync(p => p.Id == pid && p.AffiliateId == affiliateId && p.IsActive))
            throw new InventoryRuleException("Plan de Calidad no encontrado o inactivo.");
        return pid;
    }

    private async Task<Guid?> EffectivePlanAsync(Asset asset)
    {
        var pid = asset.QualityPlanId ?? asset.InventoryItem?.DefaultQualityPlanId;
        return pid is { } id && await db.QualityPlans.AnyAsync(p => p.Id == id && p.IsActive) ? id : null;
    }

    private void AddEvent(Asset a, string type, string? actor, string? notes, Guid? workOrderId) =>
        db.AssetEvents.Add(new AssetEvent
        {
            AffiliateId = a.AffiliateId, AssetId = a.Id, Type = type, Notes = notes, CreatedBy = Cut(actor, 100),
            CustomerId = a.CustomerId, CustomerSiteId = a.CustomerSiteId, WorkOrderId = workOrderId,
        });

    private static string DefaultTitle(string type, Asset? asset) =>
        asset is null ? TypeLabel(type) : $"{TypeLabel(type)} {asset.InventoryItem?.Name} · {asset.SerialNumber}";

    private static string TypeLabel(string type) => type switch
    {
        WorkOrderTypes.Installation => "Instalación",
        WorkOrderTypes.Preventive => "Preventivo",
        WorkOrderTypes.Corrective => "Correctivo",
        WorkOrderTypes.Inspection => "Inspección",
        WorkOrderTypes.Removal => "Retiro",
        WorkOrderTypes.Delivery => "Entrega",
        _ => "Servicio",
    };

    private IQueryable<WorkOrder> Query() => db.WorkOrders.AsNoTracking()
        .Include(w => w.Asset).ThenInclude(a => a!.InventoryItem)
        .Include(w => w.Customer).Include(w => w.CustomerSite)
        .Include(w => w.QualityPlan).ThenInclude(p => p!.Parameters)
        .Include(w => w.Parts).ThenInclude(p => p.InventoryItem);

    private async Task<IReadOnlyList<WorkOrderDto>> ToDtosAsync(IReadOnlyList<WorkOrder> rows)
    {
        var memberIds = rows.SelectMany(w => new[] { w.AssignedTeamMemberId, w.DoneByTeamMemberId }).Where(x => x is not null)
            .Select(x => x!.Value).Distinct().ToList();
        var members = memberIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.TeamMembers.AsNoTracking().Where(t => memberIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name);
        var ids = rows.Select(w => w.Id).ToList();
        var inspections = await db.QualityInspections.AsNoTracking().Where(i => i.WorkOrderId != null && ids.Contains(i.WorkOrderId.Value))
            .Select(i => new { WorkOrderId = i.WorkOrderId!.Value, i.Id, i.Result }).ToListAsync();
        var lotIds = rows.SelectMany(w => w.Parts).Where(p => p.InventoryLotId != null).Select(p => p.InventoryLotId!.Value).Distinct().ToList();
        var lots = lotIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.InventoryLots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.LotNumber);
        string? Name(Guid? id) => id is { } x && members.TryGetValue(x, out var n) ? n : null;

        return rows.Select(w =>
        {
            var insp = inspections.FirstOrDefault(i => i.WorkOrderId == w.Id);
            var photos = string.IsNullOrEmpty(w.PhotosJson) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(w.PhotosJson) ?? new();
            return new WorkOrderDto(w.Id, w.Type, w.Status, w.Title, w.Description,
                w.AssetId, w.Asset is null ? null : $"{w.Asset.InventoryItem?.Name} · {w.Asset.SerialNumber}", w.CustomerId, w.Customer?.Name,
                w.CustomerSiteId, w.CustomerSite?.Name, w.CustomerSite?.Address, w.CustomerSite?.GpsLat, w.CustomerSite?.GpsLng,
                w.CustomerSite?.ContactName, w.CustomerSite?.ContactPhone,
                w.AssignedTeamMemberId, Name(w.AssignedTeamMemberId), w.DoneByTeamMemberId, Name(w.DoneByTeamMemberId),
                w.ScheduledFor, w.StartedAt, w.DoneAt, w.CanceledAt, w.CancelReason, w.AssetDown,
                w.QualityPlanId, w.QualityPlan?.Name,
                w.QualityPlan?.Parameters.Where(p => p.IsActive).OrderBy(p => p.SortOrder)
                    .Select(p => new QualityParameterDto(p.Id, p.Name, p.NameEn, p.Unit, p.Kind, p.Min, p.Max, p.IsRequired, p.SortOrder, p.IsActive))
                    .ToList() ?? new List<QualityParameterDto>(),
                w.SignedByName, w.SignatureUrl, photos, w.ResolutionNotes,
                w.Parts.OrderBy(p => p.CreatedAt).Select(p => new WorkOrderPartDto(p.Id, p.InventoryItemId, p.InventoryItem?.Name ?? "",
                    p.InventoryLotId, p.InventoryLotId is { } l && lots.TryGetValue(l, out var ln) ? ln : null, p.Quantity, p.Notes)).ToList(),
                insp?.Id, insp?.Result, w.IsDemo, w.CreatedAt);
        }).ToList();
    }

    /// <summary>La parada de servicio de la ruta se atiende terminando (o cancelando) su orden: queda hecha o saltada.</summary>
    private async Task CloseRouteStopsAsync(Guid workOrderId, string status, string? notes)
    {
        var stops = await db.RouteStops.Where(s => s.WorkOrderId == workOrderId && s.Status == "pending").ToListAsync();
        foreach (var stop in stops)
        {
            stop.Status = status;
            stop.VisitedAt = DateTime.UtcNow;
            if (notes is not null) stop.Notes = notes;
        }
    }

    private static string? Https(string? url, string what)
    {
        var v = Cut(url, 500);
        if (v is null) return null;
        if (!(Uri.TryCreate(v, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            throw new InventoryRuleException($"{what} debe ser un enlace https.");
        return v;
    }

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }
}
