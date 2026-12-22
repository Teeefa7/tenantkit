using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TenantKit.Core;

namespace TenantKit.Web.Data;

/// <summary>Adds tenant id, tenant name, tenant role and platform-admin flag to the sign-in cookie.</summary>
public class TenantClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options, AppDbContext db, TenantContext tenant)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var id = await base.GenerateClaimsAsync(user);
        id.AddClaim(new Claim(AppClaims.DisplayName, user.DisplayName));
        if (user.IsPlatformAdmin) id.AddClaim(new Claim(AppClaims.PlatformAdmin, "true"));
        if (user.TenantId is { } tid)
        {
            using var _ = tenant.AsPlatform();
            var name = await db.Tenants.Where(t => t.Id == tid).Select(t => t.Name).FirstOrDefaultAsync();
            id.AddClaim(new Claim(AppClaims.TenantId, tid.ToString()));
            id.AddClaim(new Claim(AppClaims.TenantName, name ?? ""));
            id.AddClaim(new Claim(AppClaims.TenantRole, user.Role.ToString()));
        }
        return id;
    }
}
