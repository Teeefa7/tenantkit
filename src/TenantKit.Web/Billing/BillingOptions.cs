namespace TenantKit.Web.Billing;

public class BillingOptions
{
    /// <summary>"Simulated" (default, no Stripe account needed) or "Stripe".</summary>
    public string Provider { get; set; } = "Simulated";
    /// <summary>Webhook signing secret (whsec_...). Stripe gives one per endpoint; the simulator uses this one too.</summary>
    public string WebhookSecret { get; set; } = "";
    public string StripeSecretKey { get; set; } = "";
    public Dictionary<string, string> StripePrices { get; set; } = new();
}
