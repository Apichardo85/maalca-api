using Maalca.Application.Common.Interfaces;
using Maalca.Application.Services;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Maalca.Tests.Integration;

/// <summary>Prueba contra Postgres de verdad. Sin MAALCA_TEST_DB se marca como saltada; el CI siempre la define.</summary>
public sealed class DbFactAttribute : FactAttribute
{
    public DbFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(TestDatabase.BaseConnection))
            Skip = "Define MAALCA_TEST_DB con la conexión a un Postgres donde se puedan crear bases.";
    }
}

/// <summary>
/// Crea una base propia con nombre al azar, le aplica todas las migraciones y la borra al final. Nunca toca la base de la
/// cadena de conexión: solo usa ese servidor.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public static string? BaseConnection => Environment.GetEnvironmentVariable("MAALCA_TEST_DB");

    private DbContextOptions<AppDbContext>? _options;

    public AppDbContext NewContext() => new(_options!);

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(BaseConnection)) return;
        var connection = new NpgsqlConnectionStringBuilder(BaseConnection) { Database = $"maalca_test_{Guid.NewGuid():N}" };
        _options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection.ConnectionString)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)).Options;
        await using var db = NewContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_options is null) return;
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    public static RouteService Routes(AppDbContext db) => new(db, new ContainerService(db), new AuditLogService(db));
    public static PickupRouteService PickupRoutes(AppDbContext db) => new(db, Routes(db));
    public static PickupRequestService Requests(AppDbContext db) => new(db, new SilentOwner(), new CustomerService(db));

    private sealed class SilentOwner : IOwnerNotificationService
    {
        public Task NotifyAsync(Guid affiliateId, string type, string title, string? body, string titleEn, string? bodyEn, string? url, Guid? entityId) => Task.CompletedTask;
        public Task<IReadOnlyList<OwnerNotificationDto>> ListAsync(Guid affiliateId, int take) => throw new NotSupportedException();
        public Task<OwnerNotificationSummaryDto> SummaryAsync(Guid affiliateId) => throw new NotSupportedException();
        public Task MarkReadAsync(Guid affiliateId, MarkNotificationsReadRequest request) => throw new NotSupportedException();
        public Task SubscribeAsync(Guid affiliateId, PushSubscribeRequest request) => throw new NotSupportedException();
        public Task UnsubscribeAsync(Guid affiliateId, string endpoint) => throw new NotSupportedException();
    }
}

/// <summary>Una compañía de envíos lista para usar, distinta en cada prueba para que no se estorben.</summary>
public sealed record Company(Guid Id, string Slug, Guid Elmira, Guid Santiago, Guid South, Guid Box, Guid CubicFoot, Guid RouteId)
{
    public const string RouteCode = "elm19";

    public static async Task<Company> CreateAsync(TestDatabase database, string? settings = null, bool withModule = true)
    {
        await using var db = database.NewContext();
        var a = new Affiliate
        {
            Id = Guid.NewGuid(), Name = "Embarques Ejemplo", Slug = $"e-{Guid.NewGuid():N}", BusinessType = BusinessType.Embarque,
            Published = true, IsActive = true, Timezone = "America/New_York", Settings = settings ?? "{}",
            ModulosCortesia = withModule ? "embarques" : null,
        };
        ServiceZone Zone(string name, string purpose) => new() { AffiliateId = a.Id, Name = name, Purpose = purpose };
        var (elmira, santiago, south) = (Zone("Elmira", "pickup"), Zone("Santiago", "destination"), Zone("Sur", "destination"));
        var box = new CargoRate { AffiliateId = a.Id, Name = "Caja 18x18x28", Unit = CargoRateUnits.Piece, Price = 75m, RegisteredPrice = 70m };
        var foot = new CargoRate { AffiliateId = a.Id, Name = "Pie cúbico", Unit = CargoRateUnits.CubicFoot, Price = 13m };
        var route = new DeliveryRoute
        {
            AffiliateId = a.Id, Name = "Elmira", RouteDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), PublicCode = RouteCode,
            AcceptsPublicRequests = true, PickupZoneId = elmira.Id, WindowStart = new(9, 0), WindowEnd = new(14, 0),
        };
        db.AddRange(a, elmira, santiago, south, box, foot, route);
        await db.SaveChangesAsync();
        return new Company(a.Id, a.Slug!, elmira.Id, santiago.Id, south.Id, box.Id, foot.Id, route.Id);
    }
}
