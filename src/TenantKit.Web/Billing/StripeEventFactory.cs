using System.Text.Json;
using Stripe;

namespace TenantKit.Web.Billing;

/// <summary>Creates minimal Stripe event JSON payloads (used by the test checkout page and by the tests).</summary>
public static class StripeEventFactory
{
    private static string Id(string prefix) => $"{prefix}_{Guid.NewGuid():N}"[..(prefix.Length + 25)];

    public static string CheckoutCompleted(Guid tenantId, string plan, string? customerId = null, string? subscriptionId = null, string? eventId = null, long amountCents = 0) =>
        Event("checkout.session.completed", eventId, new
        {
            id = Id("cs_test"),
            @object = "checkout.session",
            client_reference_id = tenantId.ToString(),
            customer = customerId ?? Id("cus"),
            subscription = subscriptionId ?? Id("sub"),
            amount_total = amountCents,
            currency = "usd",
            mode = "subscription",
            payment_status = "paid",
            metadata = new Dictionary<string, string> { ["tenant_id"] = tenantId.ToString(), ["plan"] = plan },
        });

    public static string SubscriptionChanged(string type, Guid tenantId, string subscriptionId, string status, string plan, string? eventId = null) =>
        Event(type, eventId, new
        {
            id = subscriptionId,
            @object = "subscription",
            status,
            customer = Id("cus"),
            metadata = new Dictionary<string, string> { ["tenant_id"] = tenantId.ToString(), ["plan"] = plan },
        });

    public static string InvoiceEvent(string type, string subscriptionId, long amountCents, string? eventId = null) =>
        Event(type, eventId, new
        {
            id = Id("in"),
            @object = "invoice",
            amount_paid = type == "invoice.paid" ? amountCents : 0,
            amount_due = amountCents,
            currency = "usd",
            parent = new { type = "subscription_details", subscription_details = new { subscription = subscriptionId } },
        });

    private static string Event(string type, string? eventId, object dataObject) => JsonSerializer.Serialize(new
    {
        id = eventId ?? Id("evt"),
        @object = "event",
        api_version = StripeConfiguration.ApiVersion,
        created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        livemode = false,
        type,
        data = new { @object = dataObject },
    });
}
