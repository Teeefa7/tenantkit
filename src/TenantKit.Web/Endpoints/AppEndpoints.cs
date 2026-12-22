using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;
using TenantKit.Web.Data;
using TenantKit.Web.Services;

namespace TenantKit.Web.Endpoints;

/// <summary>Form posts from the Blazor pages (post/redirect/get). All run inside the signed-in user's tenant.</summary>
public static class AppEndpoints
{
    public static void MapAppEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/app/actions").RequireAuthorization(Policies.TenantMember);

        g.MapPost("/projects", async ([FromForm] string name, [FromForm] string? description, AppDbContext db, PlanService plans) =>
        {
            if (string.IsNullOrWhiteSpace(name)) return Results.Redirect("/app/projects?error=name");
            try { await plans.EnsureCanAddProjectAsync(); }
            catch (PlanLimitException ex) { return Results.Redirect($"/app/projects?limit={Uri.EscapeDataString(ex.Message)}"); }
            var p = new Project { Name = name.Trim(), Description = description?.Trim() };
            db.Projects.Add(p);
            await db.SaveChangesAsync();
            return Results.Redirect($"/app/projects/{p.Id}");
        });

        g.MapPost("/projects/{id:int}/delete", async (int id, AppDbContext db) =>
        {
            var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            db.Projects.Remove(p);
            await db.SaveChangesAsync();
            return Results.Redirect("/app/projects");
        }).RequireAuthorization(Policies.TenantAdmin);

        g.MapPost("/team/invite", async ([FromForm] string email, [FromForm] TenantRole role, AppDbContext db, PlanService plans) =>
        {
            if (role == TenantRole.Owner) role = TenantRole.Admin;
            try { await plans.EnsureCanInviteAsync(); }
            catch (PlanLimitException ex) { return Results.Redirect($"/app/team?limit={Uri.EscapeDataString(ex.Message)}"); }
            if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Redirect("/app/team?error=exists");
            var inv = new Invitation { Email = email.Trim().ToLowerInvariant(), Role = role };
            db.Invitations.Add(inv);
            await db.SaveChangesAsync();
            return Results.Redirect($"/app/team?invited={inv.Id}");
        }).RequireAuthorization(Policies.TenantAdmin);

        g.MapPost("/team/{userId}/remove", async (string userId, AppDbContext db, ClaimsPrincipal me, TenantContext tenant) =>
        {
            var u = await db.Users.FirstOrDefaultAsync(x => x.Id == userId && x.TenantId == tenant.TenantId);
            if (u is null || u.Role == TenantRole.Owner || u.Id == me.FindFirstValue(ClaimTypes.NameIdentifier)) return Results.Redirect("/app/team?error=remove");
            db.Users.Remove(u);
            await db.SaveChangesAsync();
            return Results.Redirect("/app/team");
        }).RequireAuthorization(Policies.TenantAdmin);
    }
}

public static class Policies
{
    public const string TenantMember = nameof(TenantMember);
    public const string TenantAdmin = nameof(TenantAdmin);
    public const string TenantOwner = nameof(TenantOwner);
    public const string PlatformAdmin = nameof(PlatformAdmin);
}
