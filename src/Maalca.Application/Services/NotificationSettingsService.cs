using Maalca.Domain.Entities;
using Maalca.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Maalca.Application.Services;

/// <summary>Correo de avisos del dueño y modo prueba. TestModeUntil null = apagado.</summary>
public record NotificationSettingsDto(string? NotificationEmail, string? ContactEmail, DateTime? TestModeUntil, bool TestModeActive);

/// <summary>NotificationEmail null = no se toca, "" = se borra (vuelve a usarse ContactEmail). TestMode true = 24 h desde ahora,
/// false = apagado, null = no se toca.</summary>
public record UpdateNotificationSettingsDto(string? NotificationEmail, bool? TestMode);

/// <summary>A dónde van los avisos al dueño: su correo de avisos, o el de contacto si no configuró uno.</summary>
public static class OwnerEmail
{
    public static string? Resolve(Affiliate a) =>
        string.IsNullOrWhiteSpace(a.NotificationEmail) ? a.ContactEmail : a.NotificationEmail;

    public static bool TestModeActive(Affiliate a) => a.TestModeUntil is { } until && until > DateTime.UtcNow;
}

public interface INotificationSettingsService
{
    Task<NotificationSettingsDto?> GetAsync(Guid affiliateId);
    Task<NotificationSettingsDto?> UpdateAsync(Guid affiliateId, UpdateNotificationSettingsDto request);
}

public class NotificationSettingsService : INotificationSettingsService
{
    public static readonly TimeSpan TestModeLength = TimeSpan.FromHours(24);
    private readonly AppDbContext _db;

    public NotificationSettingsService(AppDbContext db) => _db = db;

    public async Task<NotificationSettingsDto?> GetAsync(Guid affiliateId)
    {
        var a = await _db.Affiliates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == affiliateId);
        return a is null ? null : ToDto(a);
    }

    public async Task<NotificationSettingsDto?> UpdateAsync(Guid affiliateId, UpdateNotificationSettingsDto r)
    {
        var a = await _db.Affiliates.FirstOrDefaultAsync(x => x.Id == affiliateId);
        if (a is null) return null;
        if (r.NotificationEmail is not null)
        {
            var email = r.NotificationEmail.Trim();
            if (email.Length == 0) a.NotificationEmail = null;
            else
            {
                if (email.Length > 200 || !System.Net.Mail.MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
                    throw new ArgumentException("Escribe un correo válido. / Enter a valid email.");
                a.NotificationEmail = email.ToLowerInvariant();
            }
        }
        if (r.TestMode is { } on)
        {
            if (on && string.IsNullOrWhiteSpace(OwnerEmail.Resolve(a)))
                throw new ArgumentException("Para el modo prueba, primero pon un correo de avisos. / Set a notification email before turning on test mode.");
            a.TestModeUntil = on ? DateTime.UtcNow.Add(TestModeLength) : null;
        }
        a.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToDto(a);
    }

    private static NotificationSettingsDto ToDto(Affiliate a) =>
        new(a.NotificationEmail, a.ContactEmail, OwnerEmail.TestModeActive(a) ? a.TestModeUntil : null, OwnerEmail.TestModeActive(a));
}

/// <summary>
/// Modo prueba en un solo punto del lado del API: cada servicio que manda un correo a un cliente o tercero llama a
/// ApplyAsync sobre su request a /api/internal/notifications/*. Con el modo prueba activo agrega X-Test-Recipient con el
/// correo de avisos; maalca-web (resend-service) reemplaza ahí todos los destinatarios y antepone "[Prueba]". Se llama
/// dentro del try de cada servicio: si la lectura falla, el servicio registra el error y no manda el correo.
/// </summary>
public interface ITestModeHeader
{
    Task ApplyAsync(HttpRequestMessage request, Guid affiliateId);
}

public class TestModeHeader : ITestModeHeader
{
    public const string HeaderName = "X-Test-Recipient";
    private readonly AppDbContext _db;

    public TestModeHeader(AppDbContext db) => _db = db;

    public async Task ApplyAsync(HttpRequestMessage request, Guid affiliateId)
    {
        var a = await _db.Affiliates.AsNoTracking()
            .Where(x => x.Id == affiliateId)
            .Select(x => new { x.TestModeUntil, x.NotificationEmail, x.ContactEmail })
            .FirstOrDefaultAsync();
        if (a?.TestModeUntil is not { } until || until <= DateTime.UtcNow) return;
        var to = string.IsNullOrWhiteSpace(a.NotificationEmail) ? a.ContactEmail : a.NotificationEmail;
        if (!string.IsNullOrWhiteSpace(to)) request.Headers.Add(HeaderName, to);
    }
}
