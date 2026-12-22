using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;

namespace TenantKit.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, TenantContext tenant) : IdentityDbContext<AppUser>(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<BillingEvent> BillingEvents => Set<BillingEvent>();
    public DbSet<ProcessedWebhookEvent> ProcessedWebhookEvents => Set<ProcessedWebhookEvent>();

    // Read by the query filters on every query, so each DbContext instance sees only its tenant's rows.
    internal Guid? CurrentTenantId => tenant.TenantId;
    internal bool Bypass => tenant.BypassFilter;

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Tenant>(e =>
        {
            e.HasIndex(t => t.Slug).IsUnique();
            e.Property(t => t.Name).HasMaxLength(100);
            e.Property(t => t.Slug).HasMaxLength(60);
            e.HasIndex(t => t.ApiKeyHash);
        });
        b.Entity<AppUser>().HasIndex(u => u.TenantId);
        b.Entity<Project>().Property(p => p.Name).HasMaxLength(120);
        b.Entity<WorkItem>().Property(i => i.Title).HasMaxLength(200);
        b.Entity<Invitation>().HasIndex(i => i.Token).IsUnique();
        b.Entity<BillingEvent>().Property(x => x.Amount).HasPrecision(10, 2);
        b.Entity<ProcessedWebhookEvent>().HasKey(x => x.Id);

        // One global query filter per tenant-owned entity: WHERE TenantId = @current (unless bypassed).
        foreach (var type in b.Model.GetEntityTypes().Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
        {
            b.Entity(type.ClrType).HasIndex(nameof(ITenantOwned.TenantId));
            b.Entity(type.ClrType).HasQueryFilter(BuildFilter(type.ClrType));
        }
    }

    private LambdaExpression BuildFilter(Type clrType)
    {
        var p = Expression.Parameter(clrType, "e");
        var tenantId = Expression.Property(p, nameof(ITenantOwned.TenantId));
        var ctx = Expression.Constant(this);
        var bypass = Expression.Property(ctx, nameof(Bypass));
        var current = Expression.Property(ctx, nameof(CurrentTenantId));
        var match = Expression.Equal(Expression.Convert(tenantId, typeof(Guid?)), current);
        return Expression.Lambda(Expression.OrElse(bypass, match), p);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        StampTenant();
        return base.SaveChangesAsync(ct);
    }

    public override int SaveChanges()
    {
        StampTenant();
        return base.SaveChanges();
    }

    /// <summary>New rows get the current tenant; writing into another tenant's rows is refused.</summary>
    private void StampTenant()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
            {
                entry.Entity.TenantId = CurrentTenantId ?? throw new InvalidOperationException("No tenant selected for a tenant-owned entity.");
            }
            else if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                     && !Bypass && entry.Entity.TenantId != CurrentTenantId)
            {
                throw new InvalidOperationException("Cross-tenant write blocked.");
            }
        }
    }
}
