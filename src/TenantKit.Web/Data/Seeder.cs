using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;

namespace TenantKit.Web.Data;

/// <summary>Fake demo data: three detailed workspaces with logins, plus 21 more for the platform admin view.</summary>
public static class Seeder
{
    public const string DemoPassword = "Demo#2026";

    public static async Task SeedAsync(AppDbContext db, TenantContext tenant, UserManager<AppUser> users)
    {
        using var _ = tenant.AsPlatform();
        if (await db.Tenants.AnyAsync()) return;
        var rnd = new Random(42);
        var now = DateTime.UtcNow;

        await CreateUser(users, "admin@tenantkit.demo", "Platform Admin", null, TenantRole.Member, platformAdmin: true);

        var acme = await Workspace(db, "Acme Studio", PlanCode.Pro, now.AddMonths(-7));
        await CreateUser(users, "owner@acme.demo", "Maya Collins", acme.Id, TenantRole.Owner);
        await CreateUser(users, "admin@acme.demo", "Daniel Reyes", acme.Id, TenantRole.Admin);
        await CreateUser(users, "member@acme.demo", "Priya Shah", acme.Id, TenantRole.Member);
        foreach (var (n, e) in new[] { ("Tom Becker", "tom@acme.demo"), ("Lina Haddad", "lina@acme.demo") })
            await CreateUser(users, e, n, acme.Id, TenantRole.Member);
        db.Invitations.Add(new Invitation { TenantId = acme.Id, Email = "sara@acme.demo", Role = TenantRole.Member });
        AddProjects(db, rnd, acme.Id, ["Website redesign", "Mobile app v2", "Brand guidelines", "Q1 marketing campaign", "Client portal", "Onboarding emails", "Analytics dashboard", "Holiday promo"],
            ["Maya", "Daniel", "Priya", "Tom", "Lina"]);
        AddHistory(db, acme.Id, PlanCode.Pro, now, 7);

        var northwind = await Workspace(db, "Northwind Bakery", PlanCode.Free, now.AddDays(-12));
        await CreateUser(users, "owner@northwind.demo", "Omar Farouk", northwind.Id, TenantRole.Owner);
        await CreateUser(users, "staff@northwind.demo", "Ella Novak", northwind.Id, TenantRole.Member);
        AddProjects(db, rnd, northwind.Id, ["New menu launch", "Store opening checklist", "Supplier contracts"], ["Omar", "Ella"]);

        var harbor = await Workspace(db, "Blue Harbor Logistics", PlanCode.Business, now.AddMonths(-14));
        await CreateUser(users, "owner@blueharbor.demo", "Grace Kim", harbor.Id, TenantRole.Owner);
        await CreateUser(users, "ops@blueharbor.demo", "Victor Alvarez", harbor.Id, TenantRole.Admin);
        AddProjects(db, rnd, harbor.Id, ["Warehouse WMS rollout", "Fleet tracking", "Customs automation", "Carrier API integration", "Driver app", "Route optimization", "Invoice OCR", "Customer self-service", "Q3 audit", "ISO certification", "Data warehouse", "Returns process"],
            ["Grace", "Victor", "Hannah", "Leo"]);
        AddHistory(db, harbor.Id, PlanCode.Business, now, 14);

        string[] names = ["Lumen Dental", "Peak Fitness", "Orbit Labs", "Cedar & Co", "Nova Legal", "Atlas Travel", "Greenleaf Farms", "Pixel Forge", "Summit Realty",
            "Brightpath Tutoring", "Harbor Cafe", "Ironclad Security", "Maple Clinic", "Quantum Retail", "Riverside Events", "Solace Spa", "Tidal Media", "Urban Bikes",
            "Vertex Consulting", "Willow Interiors", "Zenith Imports"];
        foreach (var n in names)
        {
            var plan = rnd.Next(10) switch { < 5 => PlanCode.Free, < 9 => PlanCode.Pro, _ => PlanCode.Business };
            var months = rnd.Next(1, 18);
            var t = await Workspace(db, n, plan, now.AddMonths(-months).AddDays(-rnd.Next(28)));
            if (plan != PlanCode.Free && rnd.Next(8) == 0) t.Status = SubscriptionStatus.PastDue;
            AddProjects(db, rnd, t.Id, Enumerable.Range(1, rnd.Next(1, plan == PlanCode.Free ? 4 : 9)).Select(i => $"Project {i}").ToArray(), ["Alex", "Sam", "Jo"]);
            if (plan != PlanCode.Free) AddHistory(db, t.Id, plan, now, Math.Min(months, 6));
        }
        await db.SaveChangesAsync();
    }

    private static async Task<Tenant> Workspace(AppDbContext db, string name, PlanCode plan, DateTime created)
    {
        var t = new Tenant
        {
            Name = name, Slug = name.ToLowerInvariant().Replace(" & ", "-").Replace(' ', '-'), Plan = plan, CreatedAt = created,
            BillingCustomerId = plan == PlanCode.Free ? null : $"cus_demo{Guid.NewGuid():N}"[..20],
            BillingSubscriptionId = plan == PlanCode.Free ? null : $"sub_demo{Guid.NewGuid():N}"[..20],
            CurrentPeriodEnd = plan == PlanCode.Free ? null : DateTime.UtcNow.Date.AddDays(18),
        };
        db.Tenants.Add(t);
        await db.SaveChangesAsync();
        return t;
    }

    private static async Task CreateUser(UserManager<AppUser> users, string email, string name, Guid? tenantId, TenantRole role, bool platformAdmin = false)
    {
        var u = new AppUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = name, TenantId = tenantId, Role = role, IsPlatformAdmin = platformAdmin };
        var r = await users.CreateAsync(u, DemoPassword);
        if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
    }

    private static readonly string[] Tasks = ["Kickoff meeting", "Write requirements", "Wireframes", "Review with client", "Set up repository", "Build first version",
        "QA pass", "Fix review comments", "Prepare launch notes", "Go live", "Collect feedback", "Update documentation", "Budget sign-off", "Vendor call"];

    private static void AddProjects(AppDbContext db, Random rnd, Guid tenantId, string[] names, string[] people)
    {
        foreach (var n in names)
        {
            var p = new Project { TenantId = tenantId, Name = n, Description = $"Work for {n.ToLowerInvariant()}.", CreatedAt = DateTime.UtcNow.AddDays(-rnd.Next(5, 120)) };
            var count = rnd.Next(4, 9);
            foreach (var title in Tasks.OrderBy(_ => rnd.Next()).Take(count))
                p.Items.Add(new WorkItem { TenantId = tenantId, Title = title, Done = rnd.Next(100) < 45, Assignee = people[rnd.Next(people.Length)] });
            db.Projects.Add(p);
        }
    }

    private static void AddHistory(AppDbContext db, Guid tenantId, PlanCode plan, DateTime now, int months)
    {
        var p = Plans.Get(plan);
        db.BillingEvents.Add(new BillingEvent { TenantId = tenantId, Type = "upgrade", Amount = p.MonthlyPrice, Description = $"Subscribed to {p.Name} (${p.MonthlyPrice:0}/month)", CreatedAt = now.AddMonths(-months) });
        for (var m = months - 1; m >= 0; m--)
            db.BillingEvents.Add(new BillingEvent { TenantId = tenantId, Type = "payment", Amount = p.MonthlyPrice, Description = "Invoice paid", CreatedAt = now.AddMonths(-m).AddDays(-12) });
    }
}
