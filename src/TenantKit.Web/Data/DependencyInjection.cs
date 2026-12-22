using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;

namespace TenantKit.Web.Data;

public static class DependencyInjection
{
    public static IServiceCollection AddData(this IServiceCollection services, IConfiguration config)
    {
        services.AddScoped<TenantContext>();
        var provider = config["Database:Provider"] ?? "Sqlite";
        services.AddDbContext<AppDbContext>(o =>
        {
            if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
                o.UseSqlServer(config.GetConnectionString("SqlServer"));
            else
                o.UseSqlite(config.GetConnectionString("Sqlite") ?? "Data Source=tenantkit.db");
        });

        services.AddIdentityCore<AppUser>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireNonAlphanumeric = false;
                o.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<TenantClaimsFactory>()
            .AddDefaultTokenProviders();
        return services;
    }
}
