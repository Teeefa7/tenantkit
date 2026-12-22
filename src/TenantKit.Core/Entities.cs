using Microsoft.AspNetCore.Identity;

namespace TenantKit.Core;

/// <summary>Marks an entity that belongs to one tenant. The DbContext filters these by the current tenant.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

public enum PlanCode { Free, Pro, Business }

public enum SubscriptionStatus { Active, PastDue, Canceled }

public enum TenantRole { Owner, Admin, Member }

public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public PlanCode Plan { get; set; } = PlanCode.Free;
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
    public string? BillingCustomerId { get; set; }
    public string? BillingSubscriptionId { get; set; }
    public DateTime? CurrentPeriodEnd { get; set; }
    public string ApiKeyHash { get; set; } = "";
    public string ApiKeyPrefix { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AppUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public Guid? TenantId { get; set; }
    public TenantRole Role { get; set; } = TenantRole.Member;
    public bool IsPlatformAdmin { get; set; }
}

public class Project : ITenantOwned
{
    public int Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<WorkItem> Items { get; set; } = [];
}

public class WorkItem : ITenantOwned
{
    public int Id { get; set; }
    public Guid TenantId { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public required string Title { get; set; }
    public bool Done { get; set; }
    public string? Assignee { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Invitation : ITenantOwned
{
    public int Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Email { get; set; }
    public TenantRole Role { get; set; } = TenantRole.Member;
    public string Token { get; set; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(7);
    public DateTime? AcceptedAt { get; set; }
}

/// <summary>One row per billing event (payment, plan change, failure). Shown as the tenant's billing history.</summary>
public class BillingEvent : ITenantOwned
{
    public int Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Type { get; set; }
    public required string Description { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Webhook event ids already handled, so a retried delivery is processed once (idempotency).</summary>
public class ProcessedWebhookEvent
{
    public required string Id { get; set; }
    public required string Type { get; set; }
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}
