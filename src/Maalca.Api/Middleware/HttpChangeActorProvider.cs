using Maalca.Infrastructure.Data.ChangeHistory;

namespace Maalca.Api.Middleware;

/// <summary>
/// Quién guarda, según los claims que arma SupabaseAuthMiddleware. Soporte = colaborador de MaalCa en modo
/// soporte (grant de impersonation) o trabajando desde /api/ops; si no, dueño o equipo según su rol en el negocio.
/// Sin request (workers, arranque) → null = "system".
/// </summary>
public sealed class HttpChangeActorProvider : IChangeActorProvider
{
    private readonly IHttpContextAccessor _accessor;

    public HttpChangeActorProvider(IHttpContextAccessor accessor) => _accessor = accessor;

    public ChangeActor? Current()
    {
        var ctx = _accessor.HttpContext;
        var user = ctx?.User;
        var sub = user?.FindFirst("sub")?.Value;
        if (ctx == null || user == null || string.IsNullOrEmpty(sub)) return null;

        var email = user.FindFirst("email")?.Value;
        var isAdmin = user.FindFirst("platform_admin")?.Value == "true";
        var impersonating = user.FindFirst("impersonation")?.Value == "true";
        var opsRoute = ctx.Request.Path.StartsWithSegments("/api/ops", StringComparison.OrdinalIgnoreCase);

        var kind = isAdmin && (impersonating || opsRoute)
            ? "support"
            : user.FindFirst("role")?.Value == "Owner" ? "owner" : "team";

        Guid? active = Guid.TryParse(user.FindFirst("active_affiliate_id")?.Value, out var a) ? a : null;
        Guid? ticket = impersonating && Guid.TryParse(user.FindFirst("support_ticket_id")?.Value, out var t) ? t : null;

        var isOwner = isAdmin && user.FindFirst("platform_role")?.Value == "Owner";

        return new ChangeActor(sub, string.IsNullOrEmpty(email) ? null : email, kind, active, ticket, isOwner);
    }
}
