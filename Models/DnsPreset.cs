namespace DnsSwitcher.Models;

public enum DnsPresetKind
{
    Preset,
    Custom,
    AutomaticDhcp
}

public sealed record DnsPreset(
    string Id,
    string GroupName,
    string Name,
    string Description,
    string? PrimaryIpv4,
    string? SecondaryIpv4,
    string? PrimaryIpv6,
    string? SecondaryIpv6,
    string AccentHex,
    byte AccentR,
    byte AccentG,
    byte AccentB,
    DnsPresetKind Kind,
    string? PrimaryDoHTemplate = null,
    string? SecondaryDoHTemplate = null)
{
    public bool SupportsDoH => !string.IsNullOrWhiteSpace(PrimaryDoHTemplate);

    public string DisplayTitle => string.IsNullOrWhiteSpace(Description)
        ? Name
        : $"{Name} ({Description})";

    public string Ipv4Summary => (PrimaryIpv4, SecondaryIpv4) switch
    {
        ({ Length: > 0 } p, { Length: > 0 } s) => $"{p} / {s}",
        ({ Length: > 0 } p, _) => p,
        _ => string.Empty
    };
}

public static class DnsPresets
{
    public static IReadOnlyList<DnsPreset> Presets { get; } =
    [
        new DnsPreset(
            Id: "1",
            GroupName: "[AdGuard DNS]",
            Name: "AdGuard DNS - Default",
            Description: "Ads & Malware Blocking",
            PrimaryIpv4: "94.140.14.14",
            SecondaryIpv4: "94.140.15.15",
            PrimaryIpv6: "2a10:50c0::ad1:ff",
            SecondaryIpv6: "2a10:50c0::ad2:ff",
            AccentHex: "#86EFAC",
            AccentR: 134,
            AccentG: 239,
            AccentB: 172,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://dns.adguard-dns.com/dns-query",
            SecondaryDoHTemplate: "https://dns.adguard-dns.com/dns-query"),
        new DnsPreset(
            Id: "2",
            GroupName: "[AdGuard DNS]",
            Name: "AdGuard DNS - Family Protection",
            Description: "Ads + Adult + SafeSearch",
            PrimaryIpv4: "94.140.14.15",
            SecondaryIpv4: "94.140.15.16",
            PrimaryIpv6: "2a10:50c0::bad1:ff",
            SecondaryIpv6: "2a10:50c0::bad2:ff",
            AccentHex: "#22C55E",
            AccentR: 34,
            AccentG: 197,
            AccentB: 94,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://family.adguard-dns.com/dns-query",
            SecondaryDoHTemplate: "https://family.adguard-dns.com/dns-query"),
        new DnsPreset(
            Id: "3",
            GroupName: "[AdGuard DNS]",
            Name: "AdGuard DNS - Non-Filtering",
            Description: "No Blocking",
            PrimaryIpv4: "94.140.14.140",
            SecondaryIpv4: "94.140.14.141",
            PrimaryIpv6: "2a10:50c0::1:ff",
            SecondaryIpv6: "2a10:50c0::2:ff",
            AccentHex: "#16A34A",
            AccentR: 22,
            AccentG: 163,
            AccentB: 74,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://unfiltered.adguard-dns.com/dns-query",
            SecondaryDoHTemplate: "https://unfiltered.adguard-dns.com/dns-query"),
        new DnsPreset(
            Id: "4",
            GroupName: "[Cloudflare DNS]",
            Name: "Cloudflare DNS - 1.1.1.1",
            Description: "Unfiltered / Fast",
            PrimaryIpv4: "1.1.1.1",
            SecondaryIpv4: "1.0.0.1",
            PrimaryIpv6: "2606:4700:4700::1111",
            SecondaryIpv6: "2606:4700:4700::1001",
            AccentHex: "#D8B4FE",
            AccentR: 216,
            AccentG: 180,
            AccentB: 254,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://cloudflare-dns.com/dns-query",
            SecondaryDoHTemplate: "https://cloudflare-dns.com/dns-query"),
        new DnsPreset(
            Id: "5",
            GroupName: "[Cloudflare DNS]",
            Name: "Cloudflare DNS - 1.1.1.2 for Families",
            Description: "Malware Blocking",
            PrimaryIpv4: "1.1.1.2",
            SecondaryIpv4: "1.0.0.2",
            PrimaryIpv6: "2606:4700:4700::1112",
            SecondaryIpv6: "2606:4700:4700::1002",
            AccentHex: "#C084FC",
            AccentR: 192,
            AccentG: 132,
            AccentB: 252,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://security.cloudflare-dns.com/dns-query",
            SecondaryDoHTemplate: "https://security.cloudflare-dns.com/dns-query"),
        new DnsPreset(
            Id: "6",
            GroupName: "[Cloudflare DNS]",
            Name: "Cloudflare DNS - 1.1.1.3 for Families",
            Description: "Malware + Adult",
            PrimaryIpv4: "1.1.1.3",
            SecondaryIpv4: "1.0.0.3",
            PrimaryIpv6: "2606:4700:4700::1113",
            SecondaryIpv6: "2606:4700:4700::1003",
            AccentHex: "#A855F7",
            AccentR: 168,
            AccentG: 85,
            AccentB: 247,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://family.cloudflare-dns.com/dns-query",
            SecondaryDoHTemplate: "https://family.cloudflare-dns.com/dns-query"),
        new DnsPreset(
            Id: "7",
            GroupName: "[Google & Quad9 DNS]",
            Name: "Google Public DNS",
            Description: "8.8.8.8 / 8.8.4.4",
            PrimaryIpv4: "8.8.8.8",
            SecondaryIpv4: "8.8.4.4",
            PrimaryIpv6: "2001:4860:4860::8888",
            SecondaryIpv6: "2001:4860:4860::8844",
            AccentHex: "#FDE047",
            AccentR: 253,
            AccentG: 224,
            AccentB: 71,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://dns.google/dns-query",
            SecondaryDoHTemplate: "https://dns.google/dns-query"),
        new DnsPreset(
            Id: "8",
            GroupName: "[Google & Quad9 DNS]",
            Name: "Quad9 DNS",
            Description: "9.9.9.9 - Malware Blocking + DNSSEC",
            PrimaryIpv4: "9.9.9.9",
            SecondaryIpv4: "149.112.112.112",
            PrimaryIpv6: "2620:fe::fe",
            SecondaryIpv6: "2620:fe::9",
            AccentHex: "#F59E0B",
            AccentR: 245,
            AccentG: 158,
            AccentB: 11,
            Kind: DnsPresetKind.Preset,
            PrimaryDoHTemplate: "https://dns.quad9.net/dns-query",
            SecondaryDoHTemplate: "https://dns.quad9.net/dns-query")
    ];

    public static DnsPreset CustomOption { get; } = new(
        Id: "9",
        GroupName: "[Custom & System]",
        Name: "Custom DNS",
        Description: "Enter IPv4 / IPv6 Manually",
        PrimaryIpv4: null,
        SecondaryIpv4: null,
        PrimaryIpv6: null,
        SecondaryIpv6: null,
        AccentHex: "#A5F3FC",
        AccentR: 165,
        AccentG: 243,
        AccentB: 252,
        Kind: DnsPresetKind.Custom);

    public static DnsPreset AutomaticDhcpOption { get; } = new(
        Id: "10",
        GroupName: "[Custom & System]",
        Name: "Automatic (DHCP)",
        Description: "Automatic DHCP / ISP DNS",
        PrimaryIpv4: null,
        SecondaryIpv4: null,
        PrimaryIpv6: null,
        SecondaryIpv6: null,
        AccentHex: "#22D3EE",
        AccentR: 34,
        AccentG: 211,
        AccentB: 238,
        Kind: DnsPresetKind.AutomaticDhcp);

    public static IReadOnlyList<DnsPreset> AllOptions { get; } =
        [.. Presets, CustomOption, AutomaticDhcpOption];

    public static DnsPreset? FindMatchingPreset(IEnumerable<string> normalizedAddresses)
    {
        HashSet<string> activeSet = new(normalizedAddresses, StringComparer.OrdinalIgnoreCase);
        if (activeSet.Count == 0)
        {
            return null;
        }

        foreach (DnsPreset preset in Presets)
        {
            string?[] candidates = [preset.PrimaryIpv4, preset.SecondaryIpv4, preset.PrimaryIpv6, preset.SecondaryIpv6];
            foreach (string? candidate in candidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && activeSet.Contains(candidate))
                {
                    return preset;
                }
            }
        }
        return null;
    }
}
