using System.Security.Claims;

namespace TenantKit.Web.Data;

/// <summary>
/// The tenant the current request (or Blazor circuit) works for. Set from the signed-in user's claims,
/// or from the API key on /api/v1 calls. Everything tenant-owned is filtered by this value.
/// </summary>
public class TenantContext
{
    public Guid? TenantId { get; private set; }
    public bool BypassFilter { get; private set; }

    public void Set(Guid tenantId) => TenantId = tenantId;

    public void SetFromUser(ClaimsPrincipal user)
    {
        if (Guid.TryParse(user.FindFirstValue(AppClaims.TenantId), out var id)) TenantId = id;
    }

    /// <summary>Platform-wide queries (admin dashboard, webhooks, seeding). Use sparingly.</summary>
    public IDisposable AsPlatform()
    {
        BypassFilter = true;
        return new Reset(this);
    }

    private sealed class Reset(TenantContext ctx) : IDisposable
    {
        public void Dispose() => ctx.BypassFilter = false;
    }
}

public static class AppClaims
{
    public const string TenantId = "tenant_id";
    public const string TenantName = "tenant_name";
    public const string TenantRole = "tenant_role";
    public const string PlatformAdmin = "platform_admin";
    public const string DisplayName = "display_name";
}
