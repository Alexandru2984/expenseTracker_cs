using System.Security.Claims;

namespace ExpenseTracker.Api.Infrastructure;

/// <summary>
/// Resolves the real client IP for rate-limiting / partitioning.
/// Nginx verifies the Cloudflare transport and overwrites forwarded headers.
/// ForwardedHeaders normalizes RemoteIpAddress only for an explicitly trusted
/// proxy. Never trust a raw request header here, including CF-Connecting-IP.
/// </summary>
public static class ClientIp
{
    public static string Partition(HttpContext ctx)
    {
        var address = ctx.Connection.RemoteIpAddress;
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        // An IPv6 subscriber receives at least a /64, so single addresses would not limit anything.
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            ? new System.Net.IPNetwork(Network(address), 64).ToString() : address.ToString();
    }

    /// <summary>The verified account of the request, or null for anonymous requests.</summary>
    public static string? AccountPartition(HttpContext ctx) =>
        ctx.User.Identity?.IsAuthenticated == true && Guid.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? $"account:{id}" : null;

    private static System.Net.IPAddress Network(System.Net.IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new System.Net.IPAddress(bytes);
    }
}
