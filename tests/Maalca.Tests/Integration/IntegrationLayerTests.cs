using Maalca.Application.Common.DTOs;
using Maalca.Application.Common.Integrations;
using Maalca.Application.Services;
using Maalca.Application.Services.Integrations;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Maalca.Tests.Integration;

/// <summary>Capa común de integraciones (F0) contra Postgres: siembra, bandejas, check de enlaces, worker y United Bridge.</summary>
public class IntegrationLayerTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private async Task<(Guid affiliateId, IntegrationConnection connection)> ConnectionAsync(Guid providerId, string providerKey)
    {
        await using var db = database.NewContext();
        var a = new Affiliate { Id = Guid.NewGuid(), Name = "Tienda Ejemplo", Slug = $"i-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "US" };
        var c = new IntegrationConnection { Id = Guid.NewGuid(), AffiliateId = a.Id, ProviderId = providerId, Provider = providerKey, Kind = "pos" };
        db.AddRange(a, c);
        await db.SaveChangesAsync();
        return (a.Id, c);
    }

    private IntegrationJobRunner Runner(params IIntegrationJobHandler[] handlers)
    {
        var services = new ServiceCollection();
        services.AddScoped<AppDbContext>(_ => database.NewContext());
        foreach (var h in handlers) services.AddSingleton(h);
        return new IntegrationJobRunner(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<IntegrationJobRunner>.Instance);
    }

    [DbFact] public async Task Seed_has_the_three_providers_with_fixed_ids()
    {
        await using var db = database.NewContext();
        var keys = await db.IntegrationProviders.OrderBy(p => p.SortOrder).Select(p => new { p.Id, p.Key }).ToListAsync();
        Assert.Contains(keys, k => k.Id == IntegrationProvider.WellKnown.Clover && k.Key == "clover");
        Assert.Contains(keys, k => k.Id == IntegrationProvider.WellKnown.UnitedBridge && k.Key == "unitedbridge");
        Assert.Contains(keys, k => k.Id == IntegrationProvider.WellKnown.Facebook && k.Key == "facebook");
    }

    [DbFact] public async Task A_repeated_webhook_event_is_stored_once()
    {
        var (aff, c) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        await using var db = database.NewContext();
        var inbox = new IntegrationInbox(db);
        Assert.True(await inbox.RecordAsync(aff, c.Id, "evt_1", "order.updated", "{\"a\":1}"));
        Assert.False(await inbox.RecordAsync(aff, c.Id, "evt_1", "order.updated", "{\"a\":1}"));
        Assert.Equal(1, await db.IntegrationEvents.CountAsync(e => e.ConnectionId == c.Id));
    }

    [DbFact] public async Task The_same_idempotency_key_is_not_enqueued_twice()
    {
        var (_, c) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        await using (var db = database.NewContext())
        {
            var outbox = new IntegrationOutbox(db);
            Assert.NotNull(await outbox.EnqueueAsync(c, IntegrationCapability.PosSales, "pull-sales", "day-2026-12-29"));
            Assert.Null(await outbox.EnqueueAsync(c, IntegrationCapability.PosSales, "pull-sales", "day-2026-12-29"));
            await db.SaveChangesAsync();
        }
        await using (var db = database.NewContext())
        {
            Assert.Null(await new IntegrationOutbox(db).EnqueueAsync(c, IntegrationCapability.PosSales, "pull-sales", "day-2026-12-29"));
            Assert.Equal(1, await db.IntegrationJobs.CountAsync(j => j.ConnectionId == c.Id));
        }
    }

    [DbFact] public async Task An_external_link_needs_exactly_the_key_its_type_names()
    {
        var (aff, c) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        Guid customerId;
        await using (var db = database.NewContext())
        {
            var customer = new Customer { AffiliateId = aff, Name = "Cliente Ejemplo" };
            db.Add(customer);
            await db.SaveChangesAsync();
            customerId = customer.Id;
        }

        async Task<bool> Saves(ExternalLink link)
        {
            await using var db = database.NewContext();
            db.Add(link);
            try { await db.SaveChangesAsync(); return true; }
            catch (DbUpdateException) { return false; }
        }

        ExternalLink Link(ExternalEntityType type, string externalId) =>
            new() { AffiliateId = aff, ConnectionId = c.Id, ExternalType = type, ExternalId = externalId };

        Assert.False(await Saves(Link(ExternalEntityType.Customer, "none")));                                  // sin FK
        Assert.False(await Saves(Link(ExternalEntityType.Order, "wrong-type").With(l => l.CustomerId = customerId))); // tipo que no coincide
        Assert.True(await Saves(Link(ExternalEntityType.Customer, "C-1").With(l => l.CustomerId = customerId)));
        Assert.False(await Saves(Link(ExternalEntityType.Customer, "C-1").With(l => l.CustomerId = customerId)));    // mismo id externo
    }

    [DbFact] public async Task A_job_without_handler_dies_and_marks_the_connection()
    {
        var (_, c) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        Guid jobId;
        await using (var db = database.NewContext())
        {
            var job = await new IntegrationOutbox(db).EnqueueAsync(c, IntegrationCapability.PosSales, "nobody-handles-this", $"k-{Guid.NewGuid():N}");
            await db.SaveChangesAsync();
            jobId = job!.Id;
        }
        await Runner().RunJobsAsync(50, CancellationToken.None);
        await using var check = database.NewContext();
        var saved = await check.IntegrationJobs.Include(j => j.Connection).FirstAsync(j => j.Id == jobId);
        Assert.Equal(IntegrationJobStatus.Dead, saved.Status);
        Assert.Equal("error", saved.Connection!.Status);
        Assert.Contains("nobody-handles-this", saved.LastError);
    }

    [DbFact] public async Task A_transient_failure_waits_and_a_retry_succeeds()
    {
        var (aff, c) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        var handler = new FlakyHandler("flaky");
        Guid jobId;
        await using (var db = database.NewContext())
        {
            var job = await new IntegrationOutbox(db).EnqueueAsync(c, IntegrationCapability.PosSales, "flaky", $"k-{Guid.NewGuid():N}");
            await db.SaveChangesAsync();
            jobId = job!.Id;
        }
        var runner = Runner(handler);

        await runner.RunJobsAsync(50, CancellationToken.None);
        await using (var db = database.NewContext())
        {
            var j = await db.IntegrationJobs.FirstAsync(x => x.Id == jobId);
            Assert.Equal(IntegrationJobStatus.Failed, j.Status);
            Assert.True(j.NextAttemptAt > DateTime.UtcNow);
            Assert.Equal(1, j.Attempts);
        }

        // El dueño lo reintenta desde Integraciones: vuelve a la cola ya, con los intentos en cero.
        await using (var db = database.NewContext())
            await new IntegrationService(db, new IntegrationInbox(db), []).RetryJobAsync(aff, jobId);
        handler.FailNext = false;
        await runner.RunJobsAsync(50, CancellationToken.None);
        await using (var db = database.NewContext())
        {
            var j = await db.IntegrationJobs.Include(x => x.Connection).FirstAsync(x => x.Id == jobId);
            Assert.Equal(IntegrationJobStatus.Succeeded, j.Status);
            Assert.NotNull(j.Connection!.LastSyncAt);
        }
    }

    [DbFact] public async Task Overview_lists_the_catalog_with_the_connection_state()
    {
        var (aff, _) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        await using var db = database.NewContext();
        var overview = await new IntegrationService(db, new IntegrationInbox(db), []).GetOverviewAsync(aff);
        var clover = Assert.Single(overview.Providers, p => p.Key == "clover");
        Assert.NotNull(clover.Connection);
        Assert.Null(Assert.Single(overview.Providers, p => p.Key == "unitedbridge").Connection);
        Assert.Contains("PosSales", clover.Capabilities);
    }

    [DbFact] public async Task Sync_policies_are_replaced_as_a_whole()
    {
        var (aff, c) = await ConnectionAsync(IntegrationProvider.WellKnown.Clover, "clover");
        await using var db = database.NewContext();
        var svc = new IntegrationService(db, new IntegrationInbox(db), []);
        await svc.UpdateSyncPoliciesAsync(aff, c.Id, new UpdateSyncPoliciesRequest([new("Catalog", "ExternalWins"), new("Customer", "MaalcaWins")]));
        var after = await svc.UpdateSyncPoliciesAsync(aff, c.Id, new UpdateSyncPoliciesRequest([new("catalog", "readonly")]));
        var only = Assert.Single(after);
        Assert.Equal(("Catalog", "ReadOnly"), (only.Entity, only.Mode));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.UpdateSyncPoliciesAsync(aff, c.Id, new UpdateSyncPoliciesRequest([new("Catalog", "Whatever")])));
    }

    [DbFact] public async Task United_Bridge_key_is_kept_in_the_integration_connection()
    {
        await using var db = database.NewContext();
        var a = new Affiliate { Id = Guid.NewGuid(), Name = "Perfumes Ejemplo", Slug = $"u-{Guid.NewGuid():N}", BusinessType = BusinessType.Retail,
            Published = true, IsActive = true, Settings = "{}", Country = "US" };
        db.Add(a);
        await db.SaveChangesAsync();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = "clave-de-prueba-de-32-caracteres-xx" }).Build();
        var svc = new CarrierService(db, null!, null!, config);

        var dto = await svc.UpsertAccountAsync(a.Id, new UpsertCarrierAccountRequest("ub_test_key_123456789", "UPS_GROUND", "Parcel", 12, 9, 6, 0,
            "Perfumes Ejemplo", null, "10 Main St", null, "Elizabeth", "NJ", "07201", true));

        var account = await db.CarrierAccounts.AsNoTracking().Include(x => x.Connection).SingleAsync(x => x.AffiliateId == a.Id);
        Assert.NotNull(account.Connection);
        Assert.Equal(IntegrationProvider.WellKnown.UnitedBridge, account.Connection!.ProviderId);
        Assert.Equal("6789", account.Connection.CredentialsLast4);
        Assert.Equal(account.ApiKeyEnc, account.Connection.CredentialsEnc); // escritura doble mientras exista la columna vieja
        Assert.Equal("6789", dto.KeyLast4);
    }

    private sealed class FlakyHandler(string operation) : IIntegrationJobHandler
    {
        public bool FailNext { get; set; } = true;
        public string ProviderKey => "clover";
        public string Operation => operation;
        public Task HandleAsync(IntegrationJob job, IntegrationConnection connection, CancellationToken ct) =>
            FailNext ? throw new IntegrationException("Clover respondió 503.", transient: true) : Task.CompletedTask;
    }
}

internal static class TestObjectExtensions
{
    public static T With<T>(this T value, Action<T> change) { change(value); return value; }
}
