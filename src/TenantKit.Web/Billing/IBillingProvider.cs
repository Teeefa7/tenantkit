using TenantKit.Core;

namespace TenantKit.Web.Billing;

public interface IBillingProvider
{
    string Name { get; }
    /// <summary>Returns the URL the customer goes to for payment.</summary>
    Task<string> CreateCheckoutAsync(Tenant tenant, Plan plan, string email, string baseUrl);
    /// <summary>Returns the URL where the customer manages or cancels the subscription.</summary>
    Task<string> CreatePortalAsync(Tenant tenant, string baseUrl);
}
