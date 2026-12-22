using Microsoft.EntityFrameworkCore;
using TenantKit.Core;
using TenantKit.Web.Data;

namespace TenantKit.Web.Services;

public record Usage(Plan Plan, int Projects, int Members, int PendingInvites);

/// <summary>Reads the tenant's plan and usage, and enforces plan limits before writes.</summary>
public class PlanService(AppDbContext db, TenantContext tenant)
{
    public async Task<Tenant> CurrentTenantAsync()
    {
        var id = tenant.TenantId ?? throw new InvalidOperationException("No tenant.");
        return await db.Tenants.SingleAsync(t => t.Id == id);
    }

    public async Task<Usage> GetUsageAsync()
    {
        var t = await CurrentTenantAsync();
        var members = await db.Users.CountAsync(u => u.TenantId == t.Id);
        var invites = await db.Invitations.CountAsync(i => i.AcceptedAt == null && i.ExpiresAt > DateTime.UtcNow);
        return new Usage(Plans.Get(t.Plan), await db.Projects.CountAsync(), members, invites);
    }

    public async Task EnsureCanAddProjectAsync()
    {
        var u = await GetUsageAsync();
        if (u.Plan.MaxProjects is { } max && u.Projects >= max)
            throw new PlanLimitException($"The {u.Plan.Name} plan includes {max} projects. Upgrade to add more.");
    }

    public async Task EnsureCanInviteAsync()
    {
        var u = await GetUsageAsync();
        if (u.Plan.MaxMembers is { } max && u.Members + u.PendingInvites >= max)
            throw new PlanLimitException($"The {u.Plan.Name} plan includes {max} team members. Upgrade to invite more.");
    }
}
