using System.Net;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;

namespace TenantKit.Tests;

public class TenancyTests(AppFactory app) : IClassFixture<AppFactory>
{
    [Fact]
    public async Task Query_filter_returns_only_the_current_tenants_rows()
    {
        var acme = await app.TenantAsync("acme-studio");
        var northwind = await app.TenantAsync("northwind-bakery");

        var (acmeNames, nwNames) = await app.WithDbAsync(async (db, t) =>
        {
            t.Set(acme.Id);
            var a = await db.Projects.Select(p => p.Name).ToListAsync();
            t.Set(northwind.Id);
            var n = await db.Projects.Select(p => p.Name).ToListAsync();
            return (a, n);
        });

        Assert.Contains("Website redesign", acmeNames);
        Assert.DoesNotContain("New menu launch", acmeNames);
        Assert.Equal(["New menu launch", "Store opening checklist", "Supplier contracts"], nwNames.Order().ToArray());
    }

    [Fact]
    public async Task New_rows_get_the_current_tenant_and_cross_tenant_writes_are_blocked()
    {
        var acme = await app.TenantAsync("acme-studio");
        var harbor = await app.TenantAsync("blue-harbor-logistics");

        await app.WithDbAsync(async (db, t) =>
        {
            t.Set(acme.Id);
            var p = new Project { Name = "Stamped" };
            db.Projects.Add(p);
            await db.SaveChangesAsync();
            Assert.Equal(acme.Id, p.TenantId);

            db.Projects.Add(new Project { Name = "Sneaky", TenantId = harbor.Id });
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            return 0;
        });
    }

    [Fact]
    public async Task Another_workspaces_project_page_is_404()
    {
        var harborProjectId = await app.WithDbAsync(async (db, t) =>
        {
            using var _ = t.AsPlatform();
            var harbor = await db.Tenants.SingleAsync(x => x.Slug == "blue-harbor-logistics");
            return await db.Projects.Where(p => p.TenantId == harbor.Id).Select(p => p.Id).FirstAsync();
        });
        var acmeOwner = await app.SignedInAsync("owner@acme.demo");

        var res = await acmeOwner.GetAsync($"/app/projects/{harborProjectId}");

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Anonymous_users_are_sent_to_sign_in()
    {
        var res = await app.Browser().GetAsync("/app/projects");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/login", res.Headers.Location?.PathAndQuery);
    }

    [Fact]
    public async Task Members_cannot_open_billing_and_only_platform_admins_see_admin()
    {
        var member = await app.SignedInAsync("member@acme.demo");
        var billing = await member.GetAsync("/app/billing");
        Assert.Equal(HttpStatusCode.Redirect, billing.StatusCode);
        Assert.Contains("denied=1", billing.Headers.Location?.OriginalString);

        var owner = await app.SignedInAsync("owner@acme.demo");
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/app/billing")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await owner.GetAsync("/admin")).StatusCode);

        var admin = await app.SignedInAsync("admin@tenantkit.demo");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task Free_plan_blocks_the_fourth_project()
    {
        var owner = await app.SignedInAsync("owner@northwind.demo");
        var token = await AppFactory.TokenAsync(owner, "/app/projects");

        var res = await owner.PostAsync("/app/actions/projects", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["name"] = "One too many",
        }));

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Contains("limit=", res.Headers.Location?.OriginalString);
        var count = await app.WithDbAsync(async (db, t) =>
        {
            t.Set((await app.TenantAsync("northwind-bakery")).Id);
            return await db.Projects.CountAsync();
        });
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task Signup_creates_a_workspace_with_its_owner()
    {
        var c = app.Browser();
        var token = await AppFactory.TokenAsync(c, "/signup");
        var res = await c.PostAsync("/account/signup", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["company"] = "Test Widgets Ltd", ["name"] = "Jane Test",
            ["email"] = "jane@widgets.test", ["password"] = "Passw0rd!",
        }));

        Assert.Equal("/app?welcome=1", res.Headers.Location?.OriginalString);
        var t = await app.TenantAsync("test-widgets-ltd");
        Assert.Equal(PlanCode.Free, t.Plan);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/app")).StatusCode);
    }
}

public class DemoLoginTests(AppFactory app) : IClassFixture<AppFactory>
{
    [Fact]
    public async Task Demo_sign_in_works_only_for_seeded_demo_accounts()
    {
        var c = app.Browser();
        var token = await AppFactory.TokenAsync(c, "/login");
        var ok = await c.PostAsync("/account/demo-login", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["email"] = "owner@acme.demo" }));
        Assert.Equal("/app", ok.Headers.Location?.OriginalString);

        var other = app.Browser();
        token = await AppFactory.TokenAsync(other, "/login");
        var refused = await other.PostAsync("/account/demo-login", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["email"] = "jane@widgets.test" }));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, refused.StatusCode);
    }
}
