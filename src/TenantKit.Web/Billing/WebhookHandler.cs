using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;
using TenantKit.Core;
using TenantKit.Web.Data;

namespace TenantKit.Web.Billing;

public enum WebhookResult { Processed, Duplicate, Ignored, BadSignature, UnknownTenant }

/// <summary>
/// Verifies the Stripe signature, skips events already handled (idempotency), and applies the event
/// to the tenant: plan, subscription status and billing history.
/// </summary>
public class WebhookHandler(AppDbContext db, TenantContext tenant, IOptions<BillingOptions> options, ILogger<WebhookHandler> log)
{
    public async Task<WebhookResult> HandleAsync(string json, string? signatureHeader)
    {
        try
        {
            EventUtility.ValidateSignature(json, signatureHeader ?? "", options.Value.WebhookSecret, tolerance: 300);
        }
        catch (StripeException ex)
        {
            log.LogWarning("Webhook signature check failed: {Message}", ex.Message);
            return WebhookResult.BadSignature;
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var eventId = root.GetProperty("id").GetString()!;
        var type = root.GetProperty("type").GetString()!;
        var obj = root.GetProperty("data").GetProperty("object");

        using var _ = tenant.AsPlatform();
        if (await db.ProcessedWebhookEvents.AnyAsync(e => e.Id == eventId))
        {
            log.LogInformation("Webhook {EventId} ({Type}) already processed, skipped", eventId, type);
            return WebhookResult.Duplicate;
        }

        var result = type switch
        {
            "checkout.session.completed" => await OnCheckoutCompleted(obj),
            "customer.subscription.updated" or "customer.subscription.deleted" => await OnSubscriptionChanged(type, obj),
            "invoice.paid" or "invoice.payment_failed" => await OnInvoice(type, obj),
            _ => WebhookResult.Ignored,
        };

        db.ProcessedWebhookEvents.Add(new ProcessedWebhookEvent { Id = eventId, Type = type });
        await db.SaveChangesAsync();
        log.LogInformation("Webhook {EventId} ({Type}): {Result}", eventId, type, result);
        return result;
    }

    private async Task<WebhookResult> OnCheckoutCompleted(JsonElement s)
    {
        var t = await FindTenant(Str(s, "client_reference_id") ?? Meta(s, "tenant_id"));
        if (t is null) return WebhookResult.UnknownTenant;
        if (!Plans.TryParse(Meta(s, "plan"), out var plan)) return WebhookResult.Ignored;

        t.Plan = plan;
        t.Status = SubscriptionStatus.Active;
        t.BillingCustomerId = Str(s, "customer") ?? t.BillingCustomerId;
        t.BillingSubscriptionId = Str(s, "subscription") ?? t.BillingSubscriptionId;
        t.CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1);
        var p = Plans.Get(plan);
        db.BillingEvents.Add(new BillingEvent
        {
            TenantId = t.Id, Type = "upgrade", Amount = p.MonthlyPrice,
            Description = $"Subscribed to {p.Name} (${p.MonthlyPrice:0}/month)",
        });
        return WebhookResult.Processed;
    }

    private async Task<WebhookResult> OnSubscriptionChanged(string type, JsonElement sub)
    {
        var subId = Str(sub, "id");
        var t = await FindTenant(Meta(sub, "tenant_id"))
                ?? await db.Tenants.FirstOrDefaultAsync(x => x.BillingSubscriptionId == subId);
        if (t is null) return WebhookResult.UnknownTenant;

        var status = Str(sub, "status");
        if (type == "customer.subscription.deleted" || status == "canceled")
        {
            t.Plan = PlanCode.Free;
            t.Status = SubscriptionStatus.Canceled;
            t.BillingSubscriptionId = null;
            db.BillingEvents.Add(new BillingEvent { TenantId = t.Id, Type = "canceled", Description = "Subscription canceled, moved to Free" });
            return WebhookResult.Processed;
        }

        var before = t.Plan;
        if (Plans.TryParse(Meta(sub, "plan"), out var plan)) t.Plan = plan;
        t.Status = status is "past_due" or "unpaid" ? SubscriptionStatus.PastDue : SubscriptionStatus.Active;
        if (before != t.Plan)
            db.BillingEvents.Add(new BillingEvent { TenantId = t.Id, Type = "plan_change", Description = $"Plan changed from {before} to {t.Plan}" });
        return WebhookResult.Processed;
    }

    private async Task<WebhookResult> OnInvoice(string type, JsonElement inv)
    {
        // API 2025+ puts the subscription under parent.subscription_details; older versions use "subscription".
        var subId = Str(inv, "subscription");
        if (subId is null && inv.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object
            && parent.TryGetProperty("subscription_details", out var details) && details.ValueKind == JsonValueKind.Object)
            subId = Str(details, "subscription");
        var t = subId is null ? null : await db.Tenants.FirstOrDefaultAsync(x => x.BillingSubscriptionId == subId);
        if (t is null) return WebhookResult.UnknownTenant;

        if (type == "invoice.payment_failed")
        {
            t.Status = SubscriptionStatus.PastDue;
            var due = (inv.TryGetProperty("amount_due", out var d) ? d.GetInt64() : 0) / 100m;
            db.BillingEvents.Add(new BillingEvent { TenantId = t.Id, Type = "payment_failed", Amount = due, Description = "Payment failed, card needs updating" });
        }
        else
        {
            t.Status = SubscriptionStatus.Active;
            t.CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1);
            var paid = (inv.TryGetProperty("amount_paid", out var a) ? a.GetInt64() : 0) / 100m;
            db.BillingEvents.Add(new BillingEvent { TenantId = t.Id, Type = "payment", Amount = paid, Description = "Invoice paid" });
        }
        return WebhookResult.Processed;
    }

    private async Task<Tenant?> FindTenant(string? id) =>
        Guid.TryParse(id, out var g) ? await db.Tenants.FirstOrDefaultAsync(t => t.Id == g) : null;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Meta(JsonElement e, string key) =>
        e.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object ? Str(m, key) : null;
}
