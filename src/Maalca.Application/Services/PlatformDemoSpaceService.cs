using System.Text.Json;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>
/// Espacios demo de MaalCa para la home ("Ver demo en vivo") y para grabar los videos por tipo: negocios
/// ficticios con catálogo, clientes y movimiento de ejemplo. Nunca se graban clientes reales.
///
/// Cada espacio se crea como un trial sin dueño (OnboardingService.CreateTrialAsync, el mismo seed de catálogo
/// que un registro normal), se le agrega el movimiento del día (pedidos, citas, interesados), se marca
/// IsPlatformDemo y se enlaza a su pestaña en /ops/sitio si la pestaña no tiene demo.
///
/// Idempotente por tipo: si ya hay un espacio demo de ese tipo, no se crea otro (solo se enlaza si hace falta).
/// Se dispara desde /ops/sitio → Tipos de negocio ("Crear espacios demo") y, en staging, al arrancar el API.
/// Todo lo de ejemplo usa teléfonos 555 y correos @example.com: no existen.
/// </summary>
public class PlatformDemoSpaceService(AppDbContext db, IOnboardingService onboarding)
{
    public const string Actor = "espacios-demo";

    public sealed record DemoSpec(BusinessType Type, string Name, string Description, string Color);

    /// <summary>Los negocios ficticios, uno por tipo de la home. Nombres inventados que no apuntan a ningún cliente.</summary>
    public static readonly IReadOnlyList<DemoSpec> Specs =
    [
        new(BusinessType.Restaurant, "Fogón Criollo (demo)", "Espacio de demostración de MaalCa: un restaurante de comida criolla con pedidos en línea, Estación y menú en TV.", "#C2410C"),
        new(BusinessType.Barber, "Barbería El Filo (demo)", "Espacio de demostración de MaalCa: una barbería con citas en línea, cola en vivo y equipo.", "#1F2937"),
        new(BusinessType.Service, "Climatización Brisa (demo)", "Espacio de demostración de MaalCa: técnicos de aire acondicionado con agenda, propuestas y facturas.", "#0369A1"),
        new(BusinessType.Retail, "Boutique Palma (demo)", "Espacio de demostración de MaalCa: una tienda de ropa y accesorios con catálogo, carrito e inventario.", "#047857"),
        new(BusinessType.Dealer, "Autos Horizonte (demo)", "Espacio de demostración de MaalCa: un dealer con inventario de vehículos, financiamiento y pruebas de manejo.", "#1D4ED8"),
    ];

    public sealed record DemoSpaceResult(string BusinessType, Guid AffiliateId, string Slug, bool Created, bool Linked);

    public async Task<IReadOnlyList<DemoSpaceResult>> EnsureAsync(CancellationToken ct = default)
    {
        var results = new List<DemoSpaceResult>();
        foreach (var spec in Specs)
            results.Add(await EnsureOneAsync(spec, ct));
        return results;
    }

    private async Task<DemoSpaceResult> EnsureOneAsync(DemoSpec spec, CancellationToken ct)
    {
        var created = false;
        var affiliate = await db.Affiliates
            .Where(a => a.IsPlatformDemo && a.BusinessType == spec.Type)
            .OrderBy(a => a.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (affiliate is null)
        {
            var response = await onboarding.CreateTrialAsync(new OnboardingRequest(
                spec.Name, spec.Type.ToString(), Description: spec.Description, PrimaryColor: spec.Color));
            affiliate = await db.Affiliates.FirstAsync(a => a.Id == response.AffiliateId, ct);
            affiliate.IsPlatformDemo = true;
            affiliate.IsActive = true;
            affiliate.Published = true;
            await AddActivityAsync(affiliate, ct);
            await db.SaveChangesAsync(ct);
            created = true;
        }

        // Los primeros demos de staging nacieron con el slug sin acentos mal limpiado ("fog-n-criollo-demo"). Si este
        // espacio sigue siendo el demo que creamos (mismo nombre) y el slug limpio está libre, se corrige.
        if (affiliate.Name == spec.Name)
        {
            var clean = WorkService.Slugify(spec.Name);
            if (clean.Length > 0 && affiliate.Slug != clean && !await db.Affiliates.AnyAsync(a => a.Slug == clean, ct))
            {
                affiliate.Slug = clean;
                await db.SaveChangesAsync(ct);
            }
        }

        // Enlace a su pestaña de la home, solo si la pestaña existe y no tiene demo elegido a mano.
        var linked = false;
        var showcase = await db.BusinessTypeShowcases.FirstOrDefaultAsync(s => s.BusinessType == spec.Type, ct);
        if (showcase is not null && showcase.DemoAffiliateId is null)
        {
            showcase.DemoAffiliateId = affiliate.Id;
            showcase.UpdatedAt = DateTime.UtcNow;
            showcase.UpdatedBy = Actor;
            await db.SaveChangesAsync(ct);
            PlatformSiteService.InvalidateCache();
            linked = true;
        }

        return new DemoSpaceResult(spec.Type.ToString(), affiliate.Id, affiliate.Slug ?? "", created, linked);
    }

    // ── Movimiento de ejemplo ─────────────────────────────────────────────────────────────────

    private async Task AddActivityAsync(Affiliate a, CancellationToken ct)
    {
        var customers = AddCustomers(a.Id);
        switch (a.BusinessType)
        {
            case BusinessType.Restaurant:
                await AddRestaurantOrdersAsync(a, customers, ct);
                AddReservations(a.Id, customers);
                break;
            case BusinessType.Barber:
                await AddAppointmentsAsync(a.Id, customers, BarberTeam, ct);
                break;
            case BusinessType.Service:
                await RenameServicesAsync(a.Id, ServiceCatalog, ct);
                await AddAppointmentsAsync(a.Id, customers, ServiceTeam, ct);
                break;
            case BusinessType.Retail:
                await RenameRetailItemsAsync(a.Id, ct);
                await AddRetailOrdersAsync(a, customers, ct);
                break;
            case BusinessType.Dealer:
                await AddVehicleLeadsAsync(a, ct);
                break;
        }
    }

    private static readonly (string Name, string Phone, int Visits)[] CustomerSeed =
    [
        ("Ana Rodríguez", "8095550111", 9),
        ("Luis Martínez", "8095550112", 4),
        ("Carmen Peña", "8095550113", 12),
        ("Jorge Abreu", "8095550114", 2),
        ("Rosa Almonte", "8095550115", 6),
        ("Kevin Santos", "8095550116", 1),
    ];

    private List<Customer> AddCustomers(Guid affiliateId)
    {
        var list = CustomerSeed.Select((c, i) => new Customer
        {
            AffiliateId = affiliateId,
            Name = c.Name,
            Phone = c.Phone,
            Email = $"cliente{i + 1}@example.com",
            Status = "Active",
            TotalVisits = c.Visits,
            LastVisit = DateTime.UtcNow.AddDays(-(i * 3 + 1)),
            Notes = "Cliente de ejemplo",
            CreatedBy = Actor,
        }).ToList();
        db.Customers.AddRange(list);
        return list;
    }

    private static string Items(params (Guid Id, string Name, decimal Price, int Qty)[] lines) =>
        JsonSerializer.Serialize(lines.Select(l => new OrderItemDto(l.Id.ToString(), l.Name, l.Price, l.Qty)),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private async Task AddRestaurantOrdersAsync(Affiliate a, List<Customer> customers, CancellationToken ct)
    {
        var menu = await db.Products.Where(p => p.AffiliateId == a.Id).OrderBy(p => p.SortOrder).ToListAsync(ct);
        if (menu.Count < 5) return;
        var now = DateTime.UtcNow;
        (int C, (int P, int Q)[] Lines, OrderStatus Status, string Channel, string? Table, int MinutesAgo)[] seed =
        [
            (0, [(0, 2), (4, 1)], OrderStatus.Pending, "Online", null, 2),
            (1, [(2, 1)], OrderStatus.Preparing, "Online", null, 9),
            (2, [(1, 2), (4, 2)], OrderStatus.Preparing, "DineIn", "4", 14),
            (3, [(3, 1)], OrderStatus.Ready, "Online", null, 22),
            (4, [(0, 1), (2, 1)], OrderStatus.Fulfilled, "DineIn", "2", 55),
            (5, [(1, 1)], OrderStatus.Fulfilled, "Online", null, 80),
        ];
        foreach (var o in seed)
        {
            var lines = o.Lines.Select(l => (menu[l.P].Id, menu[l.P].Name, menu[l.P].Price, l.Q)).ToArray();
            var subtotal = lines.Sum(l => l.Price * l.Q);
            var created = now.AddMinutes(-o.MinutesAgo);
            db.Orders.Add(new Order
            {
                AffiliateId = a.Id,
                CustomerId = customers[o.C].Id,
                CustomerName = customers[o.C].Name,
                CustomerPhone = customers[o.C].Phone,
                ItemsJson = Items(lines),
                Subtotal = subtotal,
                Total = subtotal,
                Currency = a.Currency,
                Status = o.Status,
                Channel = o.Channel,
                TableNumber = o.Table,
                PaymentMethod = o.Channel == "Online" ? "card" : "cash",
                AcknowledgedAt = o.Status == OrderStatus.Pending ? null : created.AddMinutes(1),
                EstimatedReadyAt = created.AddMinutes(20),
                CreatedAt = created,
            });
        }
    }

    private void AddReservations(Guid affiliateId, List<Customer> customers)
    {
        var today = DateTime.UtcNow.Date;
        db.TableReservations.AddRange(
            new TableReservation { AffiliateId = affiliateId, CustomerId = customers[2].Id, CustomerName = customers[2].Name, CustomerPhone = customers[2].Phone!, Date = today, Time = "19:30", PartySize = 4, Status = "Confirmed", Notes = "Cumpleaños", CreatedBy = Actor },
            new TableReservation { AffiliateId = affiliateId, CustomerId = customers[0].Id, CustomerName = customers[0].Name, CustomerPhone = customers[0].Phone!, Date = today.AddDays(1), Time = "13:00", PartySize = 2, Status = "Requested", CreatedBy = Actor });
    }

    private static readonly (string Name, string Role)[] BarberTeam = [("Rafael Pérez", "Barbero"), ("Moisés Díaz", "Barbero"), ("Yarisa Gómez", "Recepción")];
    private static readonly (string Name, string Role)[] ServiceTeam = [("Héctor Valdez", "Técnico"), ("Julián Mejía", "Técnico")];

    private async Task AddAppointmentsAsync(Guid affiliateId, List<Customer> customers, (string Name, string Role)[] teamSeed, CancellationToken ct)
    {
        var services = await db.Services.Where(s => s.AffiliateId == affiliateId).OrderBy(s => s.SortOrder).ToListAsync(ct);
        if (services.Count == 0) return;
        var team = teamSeed.Select(t => new TeamMember
        {
            AffiliateId = affiliateId, Name = t.Name, Role = t.Role, Department = "General",
            JoinDate = DateTime.UtcNow.Date.AddYears(-1), IsActive = true, CreatedBy = Actor,
        }).ToList();
        db.TeamMembers.AddRange(team);

        var today = DateTime.UtcNow.Date;
        (int C, int S, int Day, string Time, string Status, int T)[] seed =
        [
            (0, 0, 0, "09:00", "Completed", 0),
            (1, 1, 0, "10:00", "Completed", 1),
            (2, 0, 0, "11:30", "InProgress", 0),
            (3, 2, 0, "14:00", "Confirmed", 1),
            (4, 1, 0, "16:00", "Scheduled", 0),
            (5, 3, 1, "09:30", "Scheduled", 1),
            (0, 0, 1, "15:00", "Scheduled", 0),
        ];
        foreach (var s in seed)
        {
            db.Appointments.Add(new Appointment
            {
                AffiliateId = affiliateId,
                CustomerId = customers[s.C].Id,
                ServiceId = services[Math.Min(s.S, services.Count - 1)].Id,
                Date = today.AddDays(s.Day),
                Time = s.Time,
                Status = s.Status,
                AssignedToId = team[Math.Min(s.T, team.Count - 1)].Id,
                CreatedBy = Actor,
            });
        }
    }

    private static readonly (string Name, string Desc, string Category, decimal Price, int Minutes)[] ServiceCatalog =
    [
        ("Diagnóstico a domicilio", "Revisamos tu equipo y te damos el presupuesto en el momento", "Visitas", 45m, 45),
        ("Instalación de split 12,000 BTU", "Instalación completa con soporte y tubería de hasta 3 m", "Instalaciones", 280m, 180),
        ("Mantenimiento preventivo", "Limpieza de filtros, serpentín y revisión de gas", "Mantenimiento", 65m, 60),
        ("Plan anual de mantenimiento", "4 visitas al año con prioridad en emergencias", "Planes", 220m, 60),
        ("Reparación urgente", "Atención el mismo día", "Visitas", 120m, 90),
    ];

    private async Task RenameServicesAsync(Guid affiliateId, (string Name, string Desc, string Category, decimal Price, int Minutes)[] catalog, CancellationToken ct)
    {
        var services = await db.Services.Where(s => s.AffiliateId == affiliateId).OrderBy(s => s.SortOrder).ToListAsync(ct);
        for (var i = 0; i < services.Count && i < catalog.Length; i++)
        {
            services[i].Name = catalog[i].Name;
            services[i].Description = catalog[i].Desc;
            services[i].Category = catalog[i].Category;
            services[i].Price = catalog[i].Price;
            services[i].DurationMinutes = catalog[i].Minutes;
        }
    }

    private static readonly (string Name, string Desc, string Category, decimal Price, int Stock)[] RetailCatalog =
    [
        ("Vestido de lino", "Lino fresco, corte recto. Tallas S a XL", "Ropa", 48m, 14),
        ("Camisa guayabera", "Algodón, cuatro bolsillos", "Ropa", 39m, 20),
        ("Sandalias de cuero", "Hechas a mano, suela antideslizante", "Calzado", 35m, 9),
        ("Bolso tejido", "Fibra natural con forro interior", "Accesorios", 29m, 6),
        ("Sombrero de pana", "Ala ancha, protección solar", "Accesorios", 24m, 3),
    ];

    private async Task RenameRetailItemsAsync(Guid affiliateId, CancellationToken ct)
    {
        var items = await db.InventoryItems.Where(i => i.AffiliateId == affiliateId).OrderBy(i => i.SortOrder).ToListAsync(ct);
        for (var i = 0; i < items.Count && i < RetailCatalog.Length; i++)
        {
            items[i].Name = RetailCatalog[i].Name;
            items[i].Description = RetailCatalog[i].Desc;
            items[i].Category = RetailCatalog[i].Category;
            items[i].UnitPrice = RetailCatalog[i].Price;
            // El que lleva lotes (índice 1) calcula su existencia de los lotes: no se toca.
            if (i != 1) items[i].Quantity = RetailCatalog[i].Stock;
        }
    }

    private async Task AddRetailOrdersAsync(Affiliate a, List<Customer> customers, CancellationToken ct)
    {
        var items = await db.InventoryItems.Where(i => i.AffiliateId == a.Id).OrderBy(i => i.SortOrder).ToListAsync(ct);
        if (items.Count < 5) return;
        var now = DateTime.UtcNow;
        (int C, (int I, int Q)[] Lines, OrderStatus Status, string Fulfillment, int HoursAgo)[] seed =
        [
            (0, [(0, 1), (3, 1)], OrderStatus.Paid, "pickup", 1),
            (1, [(1, 2)], OrderStatus.Paid, "shipping", 3),
            (2, [(2, 1)], OrderStatus.Fulfilled, "pickup", 20),
            (4, [(4, 1), (0, 1)], OrderStatus.Fulfilled, "shipping", 30),
        ];
        foreach (var o in seed)
        {
            var lines = o.Lines.Select(l => (items[l.I].Id, items[l.I].Name, items[l.I].UnitPrice, l.Q)).ToArray();
            var subtotal = lines.Sum(l => l.Item3 * l.Q);
            db.Orders.Add(new Order
            {
                AffiliateId = a.Id,
                CustomerId = customers[o.C].Id,
                CustomerName = customers[o.C].Name,
                CustomerPhone = customers[o.C].Phone,
                ItemsJson = Items(lines),
                Subtotal = subtotal,
                Total = subtotal,
                Currency = a.Currency,
                Status = o.Status,
                Channel = "Online",
                PaymentMethod = "card",
                FulfillmentType = o.Fulfillment,
                AcknowledgedAt = now.AddHours(-o.HoursAgo).AddMinutes(5),
                CreatedAt = now.AddHours(-o.HoursAgo),
            });
        }
    }

    private async Task AddVehicleLeadsAsync(Affiliate a, CancellationToken ct)
    {
        var cars = await db.VehicleListings.Where(v => v.AffiliateId == a.Id).OrderBy(v => v.SortOrder).ToListAsync(ct);
        if (cars.Count < 3) return;
        string Summary(VehicleListing v) => $"{v.Year} {v.Make} {v.Model} {v.Trim}".Trim();
        var now = DateTime.UtcNow;
        db.VehicleLeads.AddRange(
            new VehicleLead
            {
                AffiliateId = a.Id, VehicleListingId = cars[0].Id, VehicleSummary = Summary(cars[0]), Kind = "financing",
                Name = "Ana Rodríguez", Phone = "8095550111", Email = "cliente1@example.com", Currency = a.Currency,
                DownPayment = Math.Round(cars[0].Price * 0.2m, 0), TermMonths = 48, Status = "new", Source = "demo",
                CreatedAt = now.AddMinutes(-35),
            },
            new VehicleLead
            {
                AffiliateId = a.Id, VehicleListingId = cars[2].Id, VehicleSummary = Summary(cars[2]), Kind = "testdrive",
                Name = "Jorge Abreu", Phone = "8095550114", Email = "cliente4@example.com", PreferredAt = now.Date.AddDays(1).AddHours(15),
                Status = "contacted", Source = "demo", CreatedAt = now.AddHours(-5),
            },
            new VehicleLead
            {
                AffiliateId = a.Id, VehicleListingId = cars[1].Id, VehicleSummary = Summary(cars[1]), Kind = "tradein",
                Name = "Rosa Almonte", Phone = "8095550115", Email = "cliente5@example.com", TradeMake = "Kia", TradeModel = "Rio",
                TradeYear = DateTime.UtcNow.Year - 8, TradeMileage = 110000, TradeMileageUnit = "km", TradeCondition = "good",
                Status = "new", Source = "demo", CreatedAt = now.AddHours(-26),
            });
    }
}
