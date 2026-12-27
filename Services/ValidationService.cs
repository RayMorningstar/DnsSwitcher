using System.Net;
using System.Net.Sockets;

namespace DnsSwitcher.Services;

public static class ValidationService
{
    public static bool TryValidateIpv4(string? input, out IPAddress? address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        if (trimmed.Split('.').Length != 4)
        {
            return false;
        }

        if (!IPAddress.TryParse(trimmed, out IPAddress? parsed) ||
            parsed.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        if (IPAddress.IsLoopback(parsed) ||
            parsed.Equals(IPAddress.Any) ||
            parsed.Equals(IPAddress.Broadcast) ||
            IsIpv4Multicast(parsed))
        {
            return false;
        }

        address = parsed;
        return true;
    }

    public static bool TryValidateIpv6(string? input, out IPAddress? address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        if (!IPAddress.TryParse(trimmed, out IPAddress? parsed) ||
            parsed.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        if (IPAddress.IsLoopback(parsed) ||
            parsed.Equals(IPAddress.IPv6Any) ||
            parsed.IsIPv6Multicast ||
            parsed.IsIPv6LinkLocal)
        {
            return false;
        }

        address = parsed;
        return true;
    }

    public static bool IsValidIpv4(string? input) => TryValidateIpv4(input, out _);

    public static bool IsValidIpv6(string? input) => TryValidateIpv6(input, out _);

    public static string? NormalizeIp(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        return IPAddress.TryParse(input.Trim(), out IPAddress? parsed)
            ? parsed.ToString()
            : null;
    }

    private static bool IsIpv4Multicast(IPAddress address)
    {
        byte firstOctet = address.GetAddressBytes()[0];
        return firstOctet is >= 224 and <= 239;
    }
}
