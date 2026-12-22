using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using TenantKit.Core;
using Plan = TenantKit.Core.Plan;

namespace TenantKit.Web.Billing;

/// <summary>Real Stripe Checkout and Customer Portal. Set Billing:Provider=Stripe plus keys and price ids.</summary>
public class StripeBillingProvider(IOptions<BillingOptions> options) : IBillingProvider
{
    private readonly BillingOptions _o = options.Value;
    private StripeClient Client => new(_o.StripeSecretKey);
    public string Name => "Stripe";

    public async Task<string> CreateCheckoutAsync(Tenant tenant, Plan plan, string email, string baseUrl)
    {
        if (!_o.StripePrices.TryGetValue(plan.Code.ToString(), out var priceId))
            throw new InvalidOperationException($"No Stripe price configured for {plan.Name}.");

        var session = await new SessionService(Client).CreateAsync(new SessionCreateOptions
        {
            Mode = "subscription",
            ClientReferenceId = tenant.Id.ToString(),
            Customer = tenant.BillingCustomerId,
            CustomerEmail = tenant.BillingCustomerId is null ? email : null,
            LineItems = [new SessionLineItemOptions { Price = priceId, Quantity = 1 }],
            Metadata = new() { ["tenant_id"] = tenant.Id.ToString(), ["plan"] = plan.Code.ToString() },
            SubscriptionData = new SessionSubscriptionDataOptions
            {
                Metadata = new() { ["tenant_id"] = tenant.Id.ToString(), ["plan"] = plan.Code.ToString() },
            },
            SuccessUrl = $"{baseUrl}/app/billing?upgraded=1",
            CancelUrl = $"{baseUrl}/app/billing",
        });
        return session.Url;
    }

    public async Task<string> CreatePortalAsync(Tenant tenant, string baseUrl)
    {
        if (tenant.BillingCustomerId is null) return $"{baseUrl}/app/billing";
        var portal = await new Stripe.BillingPortal.SessionService(Client).CreateAsync(new Stripe.BillingPortal.SessionCreateOptions
        {
            Customer = tenant.BillingCustomerId,
            ReturnUrl = $"{baseUrl}/app/billing",
        });
        return portal.Url;
    }
}
