using Microsoft.AspNetCore.Identity;
using Microsoft.OpenApi;
using TenantKit.Core;
using TenantKit.Web.Billing;
using TenantKit.Web.Components;
using TenantKit.Web.Data;
using TenantKit.Web.Endpoints;
using TenantKit.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
builder.Services.AddData(builder.Configuration);
builder.Services.AddScoped<PlanService>();
builder.Services.AddScoped<ApiKeyService>();
builder.Services.AddScoped<WebhookHandler>();

builder.Services.Configure<BillingOptions>(builder.Configuration.GetSection("Billing"));
if (builder.Configuration["Billing:Provider"] == "Stripe")
    builder.Services.AddScoped<IBillingProvider, StripeBillingProvider>();
else
    builder.Services.AddScoped<IBillingProvider, SimulatedBillingProvider>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies(c => c.ApplicationCookie!.Configure(o =>
    {
        o.LoginPath = "/login";
        o.AccessDeniedPath = "/app?denied=1";
        o.Cookie.Name = "tenantkit.auth";
    }));
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.TenantMember, p => p.RequireClaim(AppClaims.TenantId))
    .AddPolicy(Policies.TenantAdmin, p => p.RequireClaim(AppClaims.TenantRole, nameof(TenantRole.Owner), nameof(TenantRole.Admin)))
    .AddPolicy(Policies.TenantOwner, p => p.RequireClaim(AppClaims.TenantRole, nameof(TenantRole.Owner)))
    .AddPolicy(Policies.PlatformAdmin, p => p.RequireClaim(AppClaims.PlatformAdmin, "true"));

builder.Services.AddTenantRateLimiting();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "TenantKit API", Version = "v1", Description = "Per-workspace REST API. Send your workspace API key in the X-Api-Key header." });
    c.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme { Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = "X-Api-Key" });
    c.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("ApiKey", doc)] = [] });
    c.DocInclusionPredicate((_, api) => api.RelativePath?.StartsWith("api/v1") == true);
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
    if (app.Configuration.GetValue("Database:Seed", true))
        await Seeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<TenantContext>(), scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>());
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseSwagger();
app.UseSwaggerUI(c => c.DocumentTitle = "TenantKit API");
app.UseAuthentication();
// Every request works inside the signed-in user's workspace.
app.Use(async (ctx, next) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true) ctx.RequestServices.GetRequiredService<TenantContext>().SetFromUser(ctx.User);
    await next();
});
app.UseAuthorization();
app.UseRateLimiter();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapAccountEndpoints();
app.MapAppEndpoints();
app.MapBillingEndpoints();
app.MapApiEndpoints();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
