using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;
using TenantKit.Web.Billing;

namespace TenantKit.Tests;

public class BillingTests(AppFactory app) : IClassFixture<AppFactory>
{
    private async Task<HttpResponseMessage> PostWebhook(string json, string? signature)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhook") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (signature is not null) req.Headers.Add("Stripe-Signature", signature);
        return await app.Browser().SendAsync(req);
    }

    [Fact]
    public async Task Webhook_with_a_wrong_signature_is_rejected()
    {
        var nw = await app.TenantAsync("northwind-bakery");
        var json = StripeEventFactory.CheckoutCompleted(nw.Id, "Pro");

        var res = await PostWebhook(json, WebhookSigner.Sign(json, "whsec_wrong"));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(PlanCode.Free, (await app.TenantAsync("northwind-bakery")).Plan);
    }

    [Fact]
    public async Task Checkout_completed_upgrades_once_even_if_Stripe_retries()
    {
        var nw = await app.TenantAsync("northwind-bakery");
        var json = StripeEventFactory.CheckoutCompleted(nw.Id, "Pro", subscriptionId: "sub_test_1", eventId: "evt_test_retry");
        var sig = WebhookSigner.Sign(json, AppFactory.WebhookSecret);

        Assert.Contains("Processed", await (await PostWebhook(json, sig)).Content.ReadAsStringAsync());
        Assert.Contains("Duplicate", await (await PostWebhook(json, sig)).Content.ReadAsStringAsync());

        var t = await app.TenantAsync("northwind-bakery");
        Assert.Equal(PlanCode.Pro, t.Plan);
        Assert.Equal("sub_test_1", t.BillingSubscriptionId);
        var upgrades = await app.WithDbAsync(async (db, ctx) => { ctx.Set(t.Id); return await db.BillingEvents.CountAsync(e => e.Type == "upgrade"); });
        Assert.Equal(1, upgrades);

        // Then a failed payment marks it past due, and cancellation drops it back to Free.
        var fail = StripeEventFactory.InvoiceEvent("invoice.payment_failed", "sub_test_1", 2900);
        await PostWebhook(fail, WebhookSigner.Sign(fail, AppFactory.WebhookSecret));
        Assert.Equal(SubscriptionStatus.PastDue, (await app.TenantAsync("northwind-bakery")).Status);

        var cancel = StripeEventFactory.SubscriptionChanged("customer.subscription.deleted", t.Id, "sub_test_1", "canceled", "Pro");
        await PostWebhook(cancel, WebhookSigner.Sign(cancel, AppFactory.WebhookSecret));
        var after = await app.TenantAsync("northwind-bakery");
        Assert.Equal(PlanCode.Free, after.Plan);
        Assert.Equal(SubscriptionStatus.Canceled, after.Status);
    }

    [Fact]
    public async Task Old_signed_events_are_rejected_to_stop_replays()
    {
        var acme = await app.TenantAsync("acme-studio");
        var json = StripeEventFactory.CheckoutCompleted(acme.Id, "Business");
        var res = await PostWebhook(json, WebhookSigner.Sign(json, AppFactory.WebhookSecret, DateTimeOffset.UtcNow.AddHours(-1)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
