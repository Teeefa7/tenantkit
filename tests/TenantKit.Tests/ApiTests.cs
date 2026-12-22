using System.Net;
using System.Net.Http.Json;
using TenantKit.Core;
using TenantKit.Web.Endpoints;
using TenantKit.Web.Services;

namespace TenantKit.Tests;

public class ApiTests(AppFactory app) : IClassFixture<AppFactory>
{
    private async Task<string> KeyFor(string slug) => await app.WithDbAsync(async (db, t) =>
    {
        t.Set((await app.TenantAsync(slug)).Id);
        return await new ApiKeyService(db, t).RotateAsync();
    });

    private HttpClient ApiClient(string? key)
    {
        var c = app.CreateClient();
        if (key is not null) c.DefaultRequestHeaders.Add("X-Api-Key", key);
        return c;
    }

    [Fact]
    public async Task Missing_or_wrong_key_is_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiClient(null).GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiClient("tk_nope").GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Free_plan_key_is_403()
    {
        var key = await KeyFor("northwind-bakery");
        Assert.Equal(HttpStatusCode.Forbidden, (await ApiClient(key).GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Pro_key_lists_only_its_own_projects_and_can_create()
    {
        var c = ApiClient(await KeyFor("acme-studio"));

        var list = await c.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects");
        Assert.NotNull(list);
        Assert.Contains(list, p => p.Name == "Mobile app v2");
        Assert.DoesNotContain(list, p => p.Name == "Fleet tracking");

        var created = await c.PostAsJsonAsync("/api/v1/projects", new CreateProjectRequest("From the API", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var otherTenantsProject = await app.WithDbAsync(async (db, t) =>
        {
            using var _ = t.AsPlatform();
            var harbor = (await app.TenantAsync("blue-harbor-logistics")).Id;
            return db.Projects.Where(p => p.TenantId == harbor).Select(p => p.Id).First();
        });
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/projects/{otherTenantsProject}/items")).StatusCode);
    }
}
