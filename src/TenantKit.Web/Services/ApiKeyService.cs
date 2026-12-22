using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TenantKit.Core;
using TenantKit.Web.Data;

namespace TenantKit.Web.Services;

/// <summary>Per-tenant API keys. Only a SHA-256 hash is stored; the full key is shown once.</summary>
public class ApiKeyService(AppDbContext db, TenantContext tenant)
{
    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public async Task<string> RotateAsync()
    {
        var t = await db.Tenants.SingleAsync(x => x.Id == tenant.TenantId);
        var key = "tk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(20)).ToLowerInvariant();
        t.ApiKeyHash = Hash(key);
        t.ApiKeyPrefix = key[..10];
        await db.SaveChangesAsync();
        return key;
    }

    public async Task<Tenant?> FindTenantAsync(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var hash = Hash(key);
        using var _ = tenant.AsPlatform();
        return await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.ApiKeyHash == hash);
    }
}
