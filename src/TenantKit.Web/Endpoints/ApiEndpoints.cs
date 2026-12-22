using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;
using TenantKit.Web.Data;
using TenantKit.Web.Services;

namespace TenantKit.Web.Endpoints;

public record ProjectDto(int Id, string Name, string? Description, int OpenItems, int DoneItems, DateTime CreatedAt);
public record CreateProjectRequest(string Name, string? Description);
public record WorkItemDto(int Id, string Title, bool Done, string? Assignee);

/// <summary>Public REST API. Callers authenticate with their workspace's API key in the X-Api-Key header.</summary>
public static class ApiEndpoints
{
    public const string RateLimitPolicy = "per-tenant";

    public static void AddTenantRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Request.Headers["X-Api-Key"].ToString() is { Length: > 0 } k ? ApiKeyService.Hash(k) : "anon",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
        });

    public static void MapApiEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/v1").WithTags("Projects API").RequireRateLimiting(RateLimitPolicy)
            .AddEndpointFilter(async (ctx, next) =>
            {
                var http = ctx.HttpContext;
                var keys = http.RequestServices.GetRequiredService<ApiKeyService>();
                var t = await keys.FindTenantAsync(http.Request.Headers["X-Api-Key"]);
                if (t is null) return Results.Problem("Missing or invalid API key.", statusCode: 401);
                if (!Plans.Get(t.Plan).ApiAccess) return Results.Problem($"API access is not included in the {t.Plan} plan.", statusCode: 403);
                http.RequestServices.GetRequiredService<TenantContext>().Set(t.Id);
                return await next(ctx);
            });

        g.MapGet("/projects", async (AppDbContext db) =>
            await db.Projects.OrderBy(p => p.Name)
                .Select(p => new ProjectDto(p.Id, p.Name, p.Description, p.Items.Count(i => !i.Done), p.Items.Count(i => i.Done), p.CreatedAt))
                .ToListAsync())
            .WithSummary("List the workspace's projects");

        g.MapGet("/projects/{id:int}/items", async (int id, AppDbContext db) =>
            await db.Projects.AnyAsync(p => p.Id == id)
                ? Results.Ok(await db.WorkItems.Where(i => i.ProjectId == id).OrderBy(i => i.Done).ThenBy(i => i.Id)
                    .Select(i => new WorkItemDto(i.Id, i.Title, i.Done, i.Assignee)).ToListAsync())
                : Results.NotFound())
            .WithSummary("List a project's work items");

        g.MapPost("/projects", async (CreateProjectRequest body, AppDbContext db, PlanService plans) =>
            {
                if (string.IsNullOrWhiteSpace(body.Name)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required."] });
                try { await plans.EnsureCanAddProjectAsync(); }
                catch (PlanLimitException ex) { return Results.Problem(ex.Message, statusCode: 402); }
                var p = new Project { Name = body.Name.Trim(), Description = body.Description };
                db.Projects.Add(p);
                await db.SaveChangesAsync();
                return Results.Created($"/api/v1/projects/{p.Id}", new ProjectDto(p.Id, p.Name, p.Description, 0, 0, p.CreatedAt));
            })
            .WithSummary("Create a project (counts toward the plan limit)");
    }
}
