using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TenantKit.Core;
using TenantKit.Web.Data;

namespace TenantKit.Tests;

/// <summary>Runs the real app against a fresh SQLite file with the demo seed.</summary>
public class AppFactory : WebApplicationFactory<Program>
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"tenantkit-test-{Guid.NewGuid():N}.db");
    public const string WebhookSecret = "whsec_test_secret";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={_db}");
        builder.UseSetting("Billing:Provider", "Simulated");
        builder.UseSetting("Billing:WebhookSecret", WebhookSecret);
    }

    public HttpClient Browser() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    public async Task<HttpClient> SignedInAsync(string email)
    {
        var c = Browser();
        var token = await TokenAsync(c, "/login");
        var res = await c.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["email"] = email, ["password"] = Seeder.DemoPassword, ["returnUrl"] = "/app",
        }));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/app", res.Headers.Location?.OriginalString);
        return c;
    }

    public static async Task<string> TokenAsync(HttpClient c, string page)
    {
        var html = await c.GetStringAsync(page);
        return Regex.Match(html, "__RequestVerificationToken\" value=\"([^\"]+)\"").Groups[1].Value;
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, TenantContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<TenantContext>());
    }

    public Task<Tenant> TenantAsync(string slug) => WithDbAsync(async (db, t) =>
    {
        using var _ = t.AsPlatform();
        return await db.Tenants.AsNoTracking().SingleAsync(x => x.Slug == slug);
    });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_db); } catch (IOException) { }
    }
}
