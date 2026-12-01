using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RackPilot;

public static class Guard
{
    public static uint Ip(string value)
    {
        var octets = value.Split('.');
        if (octets.Length != 4) throw new ArgumentException("Invalid IPv4 address.");
        uint result = 0;
        foreach (var octet in octets)
        {
            if (octet.Length == 0 || !octet.All(c => c >= '0' && c <= '9') || !byte.TryParse(octet, out var n))
                throw new ArgumentException("Invalid IPv4 address.");
            result = (result << 8) | n;
        }
        return result;
    }

    public static string Cidr(string value, bool wildcard = false)
    {
        value = value.Trim();
        // The game represents an unrestricted IP field as an empty string (or null), not '*'.
        if (wildcard && value is "*" or "") return "";
        var parts = value.Split('/');
        if (parts.Length > 2) throw new ArgumentException("Invalid IP / CIDR.");
        Ip(parts[0]);
        if (parts.Length == 2 && (!int.TryParse(parts[1], out var bits) || bits < 0 || bits > 32))
            throw new ArgumentException("Prefix length must be between 0 and 32.");
        return value;
    }

    public static int Range(int n, int min, int max, string field)
    {
        if (n < min || n > max) throw new ArgumentException($"{field}: enter a value from {min} to {max}.");
        return n;
    }

    public static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));

    public static bool LocalRequest(string host, string? origin, string? fetchSite, int port)
    {
        var expected = $"127.0.0.1:{port}";
        return host == expected && (string.IsNullOrEmpty(origin) || origin == $"http://{expected}")
            && fetchSite is not "cross-site";
    }
}
