using System.Security.Cryptography;
using System.Text;

namespace TenantKit.Web.Billing;

/// <summary>Builds a Stripe-Signature header (t=timestamp,v1=HMAC-SHA256) for simulated events and tests.</summary>
public static class WebhookSigner
{
    public static string Sign(string payload, string secret, DateTimeOffset? at = null)
    {
        var t = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{t}.{payload}"));
        return $"t={t},v1={Convert.ToHexString(mac).ToLowerInvariant()}";
    }
}
