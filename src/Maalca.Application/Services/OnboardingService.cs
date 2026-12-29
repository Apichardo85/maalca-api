using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Maalca.Application.Common;
using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Interfaces;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

public class OnboardingService : IOnboardingService
{
    private readonly AppDbContext _db;
    private readonly IAffiliateMapService _mapService;
    private readonly ICanalService _canalService;
    private readonly IServiceLogService _serviceLog;

    public OnboardingService(AppDbContext db, IAffiliateMapService mapService, ICanalService canalService, IServiceLogService serviceLog)
    {
        _db = db;
        _mapService = mapService;
        _canalService = canalService;
        _serviceLog = serviceLog;
    }

    /// <summary>
    /// Tipos que cualquiera puede elegir al registrarse. Publisher (sello editorial) no está a propósito:
    /// el único sello es Duende Ediciones, de MaalCa, y no se vende; solo se crea desde /ops (CreateTrialAsync).
    /// Professional todavía no tiene plantilla. Embarque tampoco: hasta que esté su página y el precio de su
    /// complemento, solo se crea desde /ops, con cortesía.
    /// </summary>
    private static readonly HashSet<BusinessType> SelfServeTypes = new()
    {
        BusinessType.Restaurant, BusinessType.Barber, BusinessType.Service, BusinessType.Retail,
        BusinessType.Community, BusinessType.Dealer, BusinessType.Creator,
    };

    public async Task<OnboardingResponse> OnboardAsync(string supabaseUserId, string email, OnboardingRequest request)
    {
        if (!Enum.TryParse<BusinessType>(request.BusinessType, ignoreCase: true, out var requestedType)
            || !SelfServeTypes.Contains(requestedType))
            throw new ArgumentException($"Invalid BusinessType: {request.BusinessType}");

        var existingMaps = await _mapService.GetMapsForUserAsync(supabaseUserId);
        if (existingMaps.Count > 0)
            throw new InvalidOperationException("User already has an affiliate.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var (affiliate, response) = await CreateAffiliateCoreAsync(request);

            await _mapService.CreateMapAsync(supabaseUserId, email, affiliate.Id, AffiliateRole.Owner);

            await tx.CommitAsync();
            return response;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<OnboardingResponse> CreateTrialAsync(OnboardingRequest request)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var (_, response) = await CreateAffiliateCoreAsync(request);
            // Sin CreateMapAsync — queda sin dueño hasta que se invite a alguien como Owner
            // desde /space/{slug}/equipo, o el admin lo reclame ahí mismo.
            await tx.CommitAsync();
            return response;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Validación + creación del Affiliate + seed de catálogo demo, compartido entre
    /// OnboardAsync (dueño = usuario que llama) y CreateTrialAsync (sin dueño). No abre ni
    /// cierra la transacción — eso lo maneja el caller, para que cada uno controle qué más
    /// entra en el commit (ej. CreateMapAsync en OnboardAsync).
    /// </summary>
    private async Task<(Affiliate Affiliate, OnboardingResponse Response)> CreateAffiliateCoreAsync(OnboardingRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            request.Name.Length < 2 || request.Name.Length > 100)
            throw new ArgumentException("Name must be between 2 and 100 characters.");

        if (!Enum.TryParse<BusinessType>(request.BusinessType, ignoreCase: true, out var businessType))
            throw new ArgumentException($"Invalid BusinessType: {request.BusinessType}");

        var operatorType = OperatorType.Organization;
        if (!string.IsNullOrWhiteSpace(request.OperatorType) &&
            (!Enum.TryParse(request.OperatorType, ignoreCase: true, out operatorType) || !Enum.IsDefined(operatorType)))
            throw new ArgumentException($"Invalid OperatorType: {request.OperatorType}");

        if (request.WhatsApp != null && !IsValidWhatsApp(request.WhatsApp))
            throw new ArgumentException("El número de WhatsApp debe incluir el código de país (ej. 1 para RD/USA): 18095551234");

        var slug = await GenerateUniqueSlugAsync(request.Name);

        var affiliate = new Affiliate
        {
            Name = request.Name,
            Description = request.Description?.Trim(),
            WhatsApp = request.WhatsApp?.Trim(),
            BusinessType = businessType,
            OperatorType = operatorType,
            Slug = slug,
            Plan = Plan.Free,
            PlanStatus = PlanStatus.Active,
            Published = true,
            PrimaryColor = request.PrimaryColor?.Trim(),
            LogoUrl = request.LogoUrl?.Trim(),
            Currency = string.Equals(request.Country?.Trim(), "DO", StringComparison.OrdinalIgnoreCase) ? "DOP" : "USD"
        };

        // Modo "Solo pantallas": el negocio solo quiere sus TVs. La página pública arranca
        // apagada (no la pidió) y solo quedan los módulos de pantalla; catalog se deja por si la
        // pantalla muestra menú. Cualquier otro módulo se prende después desde /ops o su panel.
        if (request.ScreensOnly == true)
        {
            affiliate.ScreensOnly = true;
            affiliate.Published = false;
            affiliate.ModulosActivos = "board,catalog,page";
        }

        _db.Affiliates.Add(affiliate);
        await _db.SaveChangesAsync();

        if (!affiliate.ScreensOnly)
        {
            SeedDemoCatalog(affiliate.Id, businessType, affiliate.Currency, affiliate.Timezone);
            // Community nace con el registro de servicios armado y una semana de conteos demo (no salen en la página).
            if (businessType == BusinessType.Community) _serviceLog.SeedDemo(affiliate.Id, affiliate.Timezone);
            await _db.SaveChangesAsync();
        }

        if (!string.IsNullOrWhiteSpace(affiliate.WhatsApp))
            await _canalService.CreateAsync(affiliate.Id,
                new CreateCanalRequest("WhatsApp", "Manual", affiliate.WhatsApp));

        var response = new OnboardingResponse(
            affiliate.Id, affiliate.Name, affiliate.Slug!,
            affiliate.BusinessType.ToString(),
            affiliate.Description, affiliate.WhatsApp,
            affiliate.PrimaryColor, affiliate.LogoUrl);

        return (affiliate, response);
    }

    private void SeedDemoCatalog(Guid affiliateId, BusinessType businessType, string? currency = null, string? timezone = null)
    {
        switch (businessType)
        {
            case BusinessType.Barber:
                AddDemoServices(affiliateId, [
                    ("Corte Clásico",    "Fade o degradado a elección",               "Cortes", 25m,  30),
                    ("Corte + Barba",    "Servicio completo, toalla caliente incluida","Combos", 40m,  45),
                    ("Solo Barba",       "Perfilado y toalla caliente",                "Barba",  18m,  20),
                    ("Diseño y Líneas",  "Corte con diseño personalizado",             "Cortes", 35m,  35),
                    ("Corte Niño",       "Menores de 12",                              "Cortes", 18m,  20),
                ]);
                break;

            case BusinessType.Service:
            case BusinessType.Professional:
                AddDemoServices(affiliateId, [
                    ("Consulta Inicial",     "Evaluación y diagnóstico",       "Consultas",    50m,  60),
                    ("Servicio Estándar",    "Atención completa",               "Servicios",   120m,  60),
                    ("Mantenimiento",        "Revisión periódica",              "Mantenimiento", 75m, 30),
                    ("Paquete Mensual",      "4 sesiones al mes",               "Paquetes",    400m,  60),
                    ("Emergencia / Urgente", "Disponibilidad prioritaria",      "Servicios",   200m,  45),
                ]);
                break;

            case BusinessType.Restaurant:
                AddDemoProducts(affiliateId, [
                    ("Mofongo de Cerdo",      "Plátano verde majado con chicharrón crocante",       "Platos fuertes", 14.99m),
                    ("Pollo Guisado",         "Pollo en salsa criolla con sazón casera",             "Platos fuertes", 12.99m),
                    ("Sancocho Dominicano",   "Siete carnes, viandas, plátano y aguacate",           "Sopas",          16.99m),
                    ("Tres Golpes",           "Mangú, huevo, queso frito y salami",                  "Desayunos",      10.99m),
                    ("Tostones con Queso",    "Plátano verde frito con queso derretido",             "Acompañantes",    6.99m),
                ]);
                break;

            case BusinessType.Creator:
            case BusinessType.Publisher:
                AddDemoProducts(affiliateId, [
                    ("Guía Digital",      "Tu primera publicación digital",              "Guías",       29.99m),
                    ("Plantillas Premium","Colección de plantillas editables",            "Plantillas",  49.99m),
                    ("Sesión 1:1",        "Consultoría o sesión personalizada",           "Consultoría", 99.99m),
                    ("Curso Completo",    "Acceso completo a todos los módulos",          "Cursos",     149.99m),
                    ("Membresía Mensual", "Contenido nuevo cada mes",                     "Membresías",  19.99m),
                ]);
                break;

            case BusinessType.Retail:
            {
                var demoItems = AddDemoInventoryItems(affiliateId, [
                    ("Producto Destacado A", "Descripción de tu producto principal", "Destacados", 29.99m),
                    ("Producto B",           "Descripción corta",                     "Categoría 1", 19.99m),
                    ("Producto C",           "Descripción corta",                     "Categoría 1", 24.99m),
                    ("Producto D",           "Descripción corta",                     "Categoría 2", 14.99m),
                    ("Producto E",           "Descripción corta",                     "Categoría 2",  9.99m),
                ]);
                AddDemoLots(affiliateId, demoItems[1], timezone);
                break;
            }

            case BusinessType.Dealer:
                AddDemoVehicles(affiliateId, currency);
                break;

            case BusinessType.Embarque:
                AddDemoEmbarques(affiliateId, currency, timezone);
                break;
        }
    }

    // Embarques: zonas, tarifario, una ruta abierta y cuatro solicitudes sin asignar (enlace, llamada y mostrador).
    // Precios pensados en USD, con la misma tasa de referencia que los vehículos si el negocio es DOP. Los teléfonos
    // son 555 (no existen) y no se crea ningún Customer: una solicitud nunca lo hace.
    private void AddDemoEmbarques(Guid affiliateId, string? currency, string? timezone)
    {
        var fx = string.Equals(currency, "DOP", StringComparison.OrdinalIgnoreCase) ? 60m : 1m;

        ServiceZone Zone(string name, string? nameEn, string purpose, int order)
        {
            var zone = new ServiceZone { AffiliateId = affiliateId, Name = name, NameEn = nameEn, Purpose = purpose, SortOrder = order };
            _db.ServiceZones.Add(zone);
            return zone;
        }
        var elmira = Zone("Elmira", "Elmira", ServiceZonePurposes.Pickup, 0);
        Zone("Binghamton", "Binghamton", ServiceZonePurposes.Pickup, 1);
        var santoDomingo = Zone("Santo Domingo", "Santo Domingo", ServiceZonePurposes.Destination, 0);
        var santiago = Zone("Santiago", "Santiago", ServiceZonePurposes.Destination, 1);
        var south = Zone("Sur", "South", ServiceZonePurposes.Destination, 2);

        CargoRate Rate(string name, string nameEn, string unit, decimal price, int order)
        {
            var rate = new CargoRate { AffiliateId = affiliateId, Name = name, NameEn = nameEn, Unit = unit, Price = price * fx, SortOrder = order };
            _db.CargoRates.Add(rate);
            return rate;
        }
        var box = Rate("Caja 18x18x28", "Box 18x18x28", CargoRateUnits.Piece, 75m, 0);
        var barrel = Rate("Tanque 55 galones", "55-gallon barrel", CargoRateUnits.Piece, 110m, 1);
        var cubicFoot = Rate("Pie cúbico", "Cubic foot", CargoRateUnits.CubicFoot, 13m, 2);
        CargoRate[] rates = [box, barrel, cubicFoot];

        var today = LocalToday(timezone);
        var daysToSaturday = ((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7;
        // Si hoy ya es sábado, el próximo: una ruta "de hoy" abierta a solicitudes nacería vencida.
        var saturday = today.AddDays(daysToSaturday == 0 ? 7 : daysToSaturday);
        var opens = new TimeOnly(9, 0);
        var closes = new TimeOnly(14, 0);
        _db.DeliveryRoutes.Add(new DeliveryRoute
        {
            AffiliateId = affiliateId, Name = "Elmira", RouteDate = saturday, Status = "planned",
            PublicCode = "elm19", AcceptsPublicRequests = true,
            PickupZoneId = elmira.Id, WindowStart = opens, WindowEnd = closes,
        });

        (string Channel, string Sender, string Phone, string Address, string Recipient, ServiceZone Destination, (CargoRate Rate, decimal Qty)[] Lines)[] requests =
        [
            (PickupRequestChannels.Link, "Ana Rodríguez", "+1 607-555-0142", "412 W Water St, Elmira, NY", "Rosa Rodríguez", santiago, [(box, 3)]),
            (PickupRequestChannels.Link, "José Martínez", "+1 607-555-0199", "88 Lake St, Elmira, NY", "Luis Martínez", santoDomingo, [(barrel, 1), (box, 2)]),
            (PickupRequestChannels.Phone, "Iglesia Betania", "+1 607-555-0117", "230 Church St, Elmira, NY", "Iglesia Betania Baní", south, [(box, 6)]),
            (PickupRequestChannels.Counter, "Carmen Peña", "+1 607-555-0163", "15 Maple Ave, Elmira, NY", "Miguel Peña", santiago, [(box, 1), (cubicFoot, 4)]),
        ];
        const int firstCode = 4821;
        for (var i = 0; i < requests.Length; i++)
        {
            var it = requests[i];
            var quote = CargoQuoteCalculator.Calculate(
                it.Lines.Select(l => new CargoQuoteItem(l.Rate.Id, l.Qty)), rates, it.Destination.Id);
            var request = new PickupRequest
            {
                AffiliateId = affiliateId, Code = firstCode + i, Channel = it.Channel,
                PickupZoneId = elmira.Id, PreferredDate = saturday, WindowStart = opens, WindowEnd = closes,
                SenderName = it.Sender, SenderPhone = it.Phone, SenderAddress = it.Address,
                RecipientName = it.Recipient, DestinationZoneId = it.Destination.Id,
                EstimatedTotal = quote.Total,
                Lines = it.Lines.Select((l, n) => new PickupRequestLine
                {
                    CargoRateId = l.Rate.Id, Description = l.Rate.Name, DeclaredQty = l.Qty,
                    EstimatedUnitPrice = quote.Lines[n].UnitPrice, SortOrder = n,
                }).ToList(),
            };
            _db.PickupRequests.Add(request);
            _db.TrackingLinks.Add(new TrackingLink
            {
                AffiliateId = affiliateId, PickupRequestId = request.Id,
                Token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)),
            });
        }
    }

    internal static DateOnly LocalToday(string? timezone)
    {
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timezone) ? "America/New_York" : timezone); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { tz = TimeZoneInfo.Utc; }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
    }

    // Dealer: 4 vehículos de ejemplo (IsDemo) para que la vitrina no nazca vacía. Precios pensados en USD;
    // si el negocio es DOP se convierten con una tasa de referencia (el dueño los reemplaza al subir los suyos).
    private void AddDemoVehicles(Guid affiliateId, string? currency)
    {
        var rate = string.Equals(currency, "DOP", StringComparison.OrdinalIgnoreCase) ? 60m : 1m;
        var year = DateTime.UtcNow.Year;
        (string Make, string Model, string Trim, int Year, decimal Price, int Mileage, string Body, string Fuel, string Drive, string Origin, bool Featured)[] items =
        [
            ("Toyota",  "RAV4",    "XLE",    year - 3, 22500m, 48000, "suv",     "gasoline", "awd", "usa",   true),
            ("Honda",   "Civic",   "EX",     year - 4, 14900m, 62000, "sedan",   "gasoline", "fwd", "usa",   false),
            ("Hyundai", "Tucson",  "SEL",    year - 2, 19800m, 31000, "crossover","gasoline","fwd", "korea", false),
            ("Toyota",  "Hilux",   "SR5",    year - 5, 26500m, 90000, "pickup",  "diesel",   "4x4", "japan", false),
        ];
        for (var i = 0; i < items.Length; i++)
        {
            var it = items[i];
            _db.VehicleListings.Add(new VehicleListing
            {
                Id = Guid.NewGuid(),
                AffiliateId = affiliateId,
                Make = it.Make,
                Model = it.Model,
                Trim = it.Trim,
                Year = it.Year,
                Condition = "used",
                Price = Math.Round(it.Price * rate, 0),
                Mileage = it.Mileage,
                MileageUnit = "km",
                Transmission = "automatic",
                FuelType = it.Fuel,
                BodyType = it.Body,
                Drivetrain = it.Drive,
                ImportOrigin = it.Origin,
                Status = "available",
                Featured = it.Featured,
                IsPubliclyVisible = true,
                SortOrder = i,
                IsDemo = true,
                Description = "Vehículo de ejemplo. Reemplázalo con tu inventario real desde el panel.",
                CreatedAt = DateTime.UtcNow,
            });
        }
    }

    private void AddDemoServices(Guid affiliateId,
        (string Name, string Desc, string Category, decimal Price, int Duration)[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            var (name, desc, category, price, duration) = items[i];
            _db.Services.Add(new Service
            {
                AffiliateId = affiliateId,
                Name = name,
                Description = desc,
                Category = category,
                Price = price,
                DurationMinutes = duration,
                IsDemo = true,
                IsPubliclyVisible = true,
                Status = "Active",
                SortOrder = i
            });
        }
    }

    private void AddDemoProducts(Guid affiliateId,
        (string Name, string Desc, string Category, decimal Price)[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            var (name, desc, category, price) = items[i];
            _db.Products.Add(new Product
            {
                AffiliateId = affiliateId,
                Name = name,
                Description = desc,
                Category = category,
                Price = price,
                IsDemo = true,
                IsPubliclyVisible = true,
                Status = "Active",
                SortOrder = i
            });
        }
    }

    private List<InventoryItem> AddDemoInventoryItems(Guid affiliateId,
        (string Name, string Desc, string Category, decimal Price)[] items)
    {
        var added = new List<InventoryItem>();
        for (var i = 0; i < items.Length; i++)
        {
            var (name, desc, category, price) = items[i];
            var item = new InventoryItem
            {
                AffiliateId = affiliateId,
                Name = name,
                Description = desc,
                Category = category,
                UnitPrice = price,
                Quantity = 0,
                IsDemo = true,
                IsPubliclyVisible = true,
                Status = "Active",
                SortOrder = i,
                // Ficha técnica de ejemplo en el destacado, para que el dueño vea dónde va (presentación, material...).
                Specs = i == 0 ? DemoSpecs : null,
            };
            _db.InventoryItems.Add(item);
            added.Add(item);
        }
        return added;
    }

    // Lotes de ejemplo: un producto llevado por lote, con un proveedor y una recepción de dos lotes (uno entra en el
    // aviso de 60 días y otro vence lejos), para que la pantalla de lotes y "por vencer" no nazca vacía. Todo IsDemo:
    // el aviso diario no lo toma y borrar el producto demo se lo lleva entero.
    private void AddDemoLots(Guid affiliateId, InventoryItem item, string? timezone)
    {
        var today = Maalca.Application.Inventory.StockLedger.Today(timezone);
        item.TrackingMode = InventoryTrackingModes.Lot;
        var supplier = new Supplier { AffiliateId = affiliateId, Name = "Proveedor de ejemplo", Notes = "Datos de ejemplo: edítalo o bórralo.", IsDemo = true };
        var receipt = new InventoryReceipt
        {
            AffiliateId = affiliateId, SupplierId = supplier.Id, Reference = "DEMO-001", IsDemo = true,
            Notes = "Recepción de ejemplo con dos lotes.",
        };
        _db.Suppliers.Add(supplier);
        _db.InventoryReceipts.Add(receipt);
        foreach (var (number, days, qty) in new[] { ("DEMO-A", 45, 12m), ("DEMO-B", 240, 24m) })
        {
            var lot = new InventoryLot
            {
                AffiliateId = affiliateId, InventoryItemId = item.Id, LotNumber = number, ExpiresAt = today.AddDays(days),
                ManufacturedAt = today.AddDays(-30), IsDemo = true,
            };
            var line = new InventoryReceiptLine { ReceiptId = receipt.Id, InventoryItemId = item.Id, InventoryLotId = lot.Id, Quantity = qty, UnitCost = Math.Round(item.UnitPrice * 0.55m, 2) };
            _db.InventoryLots.Add(lot);
            _db.InventoryReceiptLines.Add(line);
            Maalca.Application.Inventory.StockLedger.ReceiveIntoLot(_db, item, lot, qty,
                Maalca.Application.Inventory.StockSource.Receipt(line.Id), "Recepción DEMO-001 (ejemplo)");
        }
    }

    private static readonly string DemoSpecs = JsonArrayField.Serialize(new[]
    {
        new ProductSpecDto("Presentación", "Caja de 10 unidades", "Package", "Box of 10"),
        new ProductSpecDto("Material", "Por definir", "Material", "To be defined"),
    });

    internal static bool IsValidWhatsApp(string phone)
    {
        var digits = Regex.Replace(phone, @"[^\d]", "");
        return digits.Length >= 11 && digits.Length <= 15;
    }

    private async Task<string> GenerateUniqueSlugAsync(string name)
    {
        var baseSlug = Regex.Replace(name.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "-").Trim('-');

        if (!await _db.Affiliates.AnyAsync(a => a.Slug == baseSlug))
            return baseSlug;

        for (var i = 2; ; i++)
        {
            var candidate = $"{baseSlug}-{i}";
            if (!await _db.Affiliates.AnyAsync(a => a.Slug == candidate))
                return candidate;
        }
    }
}
