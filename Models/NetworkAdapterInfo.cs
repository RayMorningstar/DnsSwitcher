namespace DnsSwitcher.Models;

public sealed record NetworkAdapterInfo(
    int InterfaceIndex,
    string InterfaceGuid,
    string Name,
    string Description,
    bool IsUp,
    bool IsPhysical,
    bool IsVirtual,
    bool HasDefaultRoute,
    int RouteMetric,
    bool IsIpv6Enabled,
    bool IsStaticIpv4,
    bool IsStaticIpv6,
    IReadOnlyList<string> ActiveIpv4Dns,
    IReadOnlyList<string> ActiveIpv6Dns,
    string? DhcpDefaultIpv4Dns,
    bool IsVpnActive,
    string? VpnWarning,
    DnsPreset? MatchedPreset);

public sealed record DnsConfigurationSnapshot(
    bool WasStaticIpv4,
    IReadOnlyList<string> PreviousIpv4Dns,
    bool WasStaticIpv6,
    IReadOnlyList<string> PreviousIpv6Dns);

public sealed record DnsApplyResult(
    bool Success,
    string Message,
    bool RolledBack,
    bool UsedIpv4OnlyFallback,
    NetworkAdapterInfo? UpdatedAdapter);

public sealed record DnsSpeedTestResult(
    string Id,
    string Name,
    string? ServerIp,
    bool IsReachable,
    int LatencyMs,
    string? ErrorMessage);
