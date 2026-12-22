using TenantKit.Core;

namespace TenantKit.Web.Billing;

/// <summary>
/// Demo provider: sends the user to a local test checkout page. Paying there produces a Stripe-format,
/// HMAC-signed webhook event that goes through the same verification and handler as real Stripe events.
/// </summary>
public class SimulatedBillingProvider : IBillingProvider
{
    public string Name => "Simulated";

    public Task<string> CreateCheckoutAsync(Tenant tenant, Plan plan, string email, string baseUrl) =>
        Task.FromResult($"{baseUrl}/billing/test-checkout?plan={plan.Code}");

    public Task<string> CreatePortalAsync(Tenant tenant, string baseUrl) =>
        Task.FromResult($"{baseUrl}/billing/test-portal");
}
