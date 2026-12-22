using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;
using TenantKit.Web.Data;

namespace TenantKit.Web.Endpoints;

public static partial class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/account");

        g.MapPost("/login", async ([FromForm] string email, [FromForm] string password, [FromForm] string? returnUrl,
            SignInManager<AppUser> signIn) =>
        {
            var result = await signIn.PasswordSignInAsync(email, password, isPersistent: true, lockoutOnFailure: true);
            if (!result.Succeeded) return Results.Redirect("/login?error=1");
            return Results.LocalRedirect(SafeReturn(returnUrl));
        });

        // Self-service signup: creates the tenant (workspace) and its Owner in one step, on the Free plan.
        g.MapPost("/signup", async ([FromForm] string company, [FromForm] string name, [FromForm] string email, [FromForm] string password,
            AppDbContext db, TenantContext tenant, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            company = company.Trim();
            if (company.Length is < 2 or > 100) return Results.Redirect("/signup?error=company");
            if (await users.FindByEmailAsync(email) is not null) return Results.Redirect("/signup?error=email");

            var t = new Tenant { Name = company, Slug = await UniqueSlug(db, tenant, company) };
            db.Tenants.Add(t);
            await db.SaveChangesAsync();

            var user = new AppUser { UserName = email, Email = email, DisplayName = name.Trim(), TenantId = t.Id, Role = TenantRole.Owner };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                db.Tenants.Remove(t);
                await db.SaveChangesAsync();
                return Results.Redirect("/signup?error=password");
            }
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Redirect("/app?welcome=1");
        });

        // Accept an invitation: creates the member inside the inviting tenant.
        g.MapPost("/accept-invite", async ([FromForm] string token, [FromForm] string name, [FromForm] string password,
            AppDbContext db, TenantContext tenant, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            Invitation? inv;
            using (tenant.AsPlatform())
                inv = await db.Invitations.FirstOrDefaultAsync(i => i.Token == token && i.AcceptedAt == null && i.ExpiresAt > DateTime.UtcNow);
            if (inv is null) return Results.Redirect("/login?error=invite");

            tenant.Set(inv.TenantId);
            var user = new AppUser { UserName = inv.Email, Email = inv.Email, DisplayName = name.Trim(), TenantId = inv.TenantId, Role = inv.Role };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded) return Results.Redirect($"/invite/{token}?error=1");
            inv.AcceptedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Redirect("/app");
        });

        // One-click demo sign-in, so visitors can try each role without typing a password. Development only, seeded *.demo accounts only.
        g.MapPost("/demo-login", async ([FromForm] string email, IHostEnvironment env, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            if (!env.IsDevelopment() || !email.EndsWith(".demo", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            var user = await users.FindByEmailAsync(email);
            if (user is null) return Results.Redirect("/login?error=1");
            await signIn.SignInAsync(user, isPersistent: false);
            return Results.Redirect(user.IsPlatformAdmin ? "/admin" : "/app");
        });

        g.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.Redirect("/");
        });
    }

    private static string SafeReturn(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith('/') && !url.StartsWith("//") ? url : "/app";

    private static async Task<string> UniqueSlug(AppDbContext db, TenantContext tenant, string name)
    {
        var baseSlug = NonSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');
        if (baseSlug.Length == 0) baseSlug = "workspace";
        if (baseSlug.Length > 50) baseSlug = baseSlug[..50];
        var slug = baseSlug;
        using var _ = tenant.AsPlatform();
        for (var i = 2; await db.Tenants.AnyAsync(t => t.Slug == slug); i++) slug = $"{baseSlug}-{i}";
        return slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();
}
