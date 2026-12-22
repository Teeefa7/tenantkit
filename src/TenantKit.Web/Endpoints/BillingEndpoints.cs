using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TenantKit.Core;
using TenantKit.Web.Billing;
using TenantKit.Web.Data;
using TenantKit.Web.Services;

namespace TenantKit.Web.Endpoints;

public static class BillingEndpoints
{
    public static void MapBillingEndpoints(this WebApplication app)
    {
        // Stripe calls this. No auth cookie: trust comes from the signature check.
        app.MapPost("/api/billing/webhook", async (HttpRequest req, WebhookHandler handler) =>
        {
            using var reader = new StreamReader(req.Body);
            var json = await reader.ReadToEndAsync();
            var result = await handler.HandleAsync(json, req.Headers["Stripe-Signature"]);
            return result == WebhookResult.BadSignature ? Results.BadRequest(new { error = "Invalid signature" }) : Results.Ok(new { result = result.ToString() });
        }).DisableAntiforgery().ExcludeFromDescription();

        var g = app.MapGroup("/billing").RequireAuthorization(Policies.TenantOwner);

        g.MapPost("/checkout", async ([FromForm] string plan, HttpRequest req, ClaimsPrincipal user, PlanService plans, IBillingProvider billing) =>
        {
            if (!Plans.TryParse(plan, out var code) || code == PlanCode.Free) return Results.Redirect("/app/billing");
            var t = await plans.CurrentTenantAsync();
            var url = await billing.CreateCheckoutAsync(t, Plans.Get(code), user.FindFirstValue(ClaimTypes.Email) ?? "", BaseUrl(req));
            return Results.Redirect(url);
        });

        g.MapPost("/portal", async (HttpRequest req, PlanService plans, IBillingProvider billing) =>
            Results.Redirect(await billing.CreatePortalAsync(await plans.CurrentTenantAsync(), BaseUrl(req))));

        // Test checkout (Simulated provider only): builds a signed Stripe-format event and runs it through the webhook handler.
        g.MapPost("/test-checkout/pay", async ([FromForm] string plan, TenantContext tenant, WebhookHandler handler, IOptions<BillingOptions> opt) =>
        {
            if (opt.Value.Provider != "Simulated" || !Plans.TryParse(plan, out var code)) return Results.NotFound();
            var json = StripeEventFactory.CheckoutCompleted(tenant.TenantId!.Value, code.ToString(), amountCents: (long)(Plans.Get(code).MonthlyPrice * 100));
            await handler.HandleAsync(json, WebhookSigner.Sign(json, opt.Value.WebhookSecret));
            return Results.Redirect("/app/billing?upgraded=1");
        });

        g.MapPost("/test-portal/{action}", async (string action, PlanService plans, WebhookHandler handler, IOptions<BillingOptions> opt) =>
        {
            if (opt.Value.Provider != "Simulated") return Results.NotFound();
            var t = await plans.CurrentTenantAsync();
            var sub = t.BillingSubscriptionId ?? "sub_demo";
            var json = action switch
            {
                "cancel" => StripeEventFactory.SubscriptionChanged("customer.subscription.deleted", t.Id, sub, "canceled", t.Plan.ToString()),
                "fail" => StripeEventFactory.InvoiceEvent("invoice.payment_failed", sub, (long)(Plans.Get(t.Plan).MonthlyPrice * 100)),
                "pay" => StripeEventFactory.InvoiceEvent("invoice.paid", sub, (long)(Plans.Get(t.Plan).MonthlyPrice * 100)),
                _ => null,
            };
            if (json is null) return Results.NotFound();
            await handler.HandleAsync(json, WebhookSigner.Sign(json, opt.Value.WebhookSecret));
            return Results.Redirect("/app/billing");
        });
    }

    private static string BaseUrl(HttpRequest r) => $"{r.Scheme}://{r.Host}";
}
