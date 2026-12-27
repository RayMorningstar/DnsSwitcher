using System.Diagnostics;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using DnsSwitcher.Models;
using Microsoft.Win32;

namespace DnsSwitcher.Services;

public sealed class DnsService
{
    private static readonly HttpClient HttpProbeClient = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    private static readonly string[] VpnKeywords =
    [
        "wireguard", "wintun", "openvpn", "tap-windows", "cisco", "anyconnect",
        "protonvpn", "nordlynx", "tailscale", "fortinet", "pulse", "warp", "vpn", "tunnel"
    ];

    private readonly DnsSpeedTestService _speedTestService;

    public DnsService(DnsSpeedTestService? speedTestService = null)
    {
        _speedTestService = speedTestService ?? new DnsSpeedTestService();
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern bool DnsFlushResolverCacheNative();

    public Task<IReadOnlyList<NetworkAdapterInfo>> GetActiveAdaptersAsync(CancellationToken cancellationToken = default)
        => Task.Run(() => GetActiveAdaptersInternal(), cancellationToken);

    public async Task<NetworkAdapterInfo?> GetPrimaryAdapterAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<NetworkAdapterInfo> adapters = await GetActiveAdaptersAsync(cancellationToken).ConfigureAwait(false);
        return adapters.Count > 0 ? adapters[0] : null;
    }

    public async Task<bool> FlushDnsCacheAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (DnsFlushResolverCacheNative())
            {
                return true;
            }
        }
        catch {}

        (int exitCode, _, _) = await RunSilentProcessAsync("ipconfig.exe", "/flushdns", cancellationToken).ConfigureAwait(false);
        return exitCode == 0;
    }

    public async Task<DnsApplyResult> ApplyPresetAsync(
        NetworkAdapterInfo adapter,
        DnsPreset preset,
        CancellationToken cancellationToken = default)
    {
        if (preset.Kind == DnsPresetKind.AutomaticDhcp)
        {
            return await ResetToDhcpAsync(adapter, cancellationToken).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(preset.PrimaryIpv4))
        {
            return new DnsApplyResult(false, "Selected preset does not define a primary IPv4 DNS address.", false, false, adapter);
        }

        return await ApplyDnsAsync(
            adapter,
            preset.PrimaryIpv4,
            preset.SecondaryIpv4,
            preset.PrimaryIpv6,
            preset.SecondaryIpv6,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<DnsApplyResult> ApplyDnsAsync(
        NetworkAdapterInfo adapter,
        string primaryIpv4,
        string? secondaryIpv4 = null,
        string? primaryIpv6 = null,
        string? secondaryIpv6 = null,
        CancellationToken cancellationToken = default)
    {
        if (!ValidationService.TryValidateIpv4(primaryIpv4, out IPAddress? parsedPrimaryV4) || parsedPrimaryV4 is null)
        {
            return new DnsApplyResult(false, "Primary IPv4 DNS address is invalid.", false, false, adapter);
        }

        string normalizedPrimaryV4 = parsedPrimaryV4.ToString();
        string? normalizedSecondaryV4 = null;
        if (!string.IsNullOrWhiteSpace(secondaryIpv4))
        {
            if (!ValidationService.TryValidateIpv4(secondaryIpv4, out IPAddress? parsedSecondaryV4) || parsedSecondaryV4 is null)
            {
                return new DnsApplyResult(false, "Secondary IPv4 DNS address is invalid.", false, false, adapter);
            }
            if (!string.Equals(parsedSecondaryV4.ToString(), normalizedPrimaryV4, StringComparison.Ordinal))
            {
                normalizedSecondaryV4 = parsedSecondaryV4.ToString();
            }
        }

        string? normalizedPrimaryV6 = null;
        string? normalizedSecondaryV6 = null;
        if (!string.IsNullOrWhiteSpace(primaryIpv6))
        {
            if (!ValidationService.TryValidateIpv6(primaryIpv6, out IPAddress? parsedPrimaryV6) || parsedPrimaryV6 is null)
            {
                return new DnsApplyResult(false, "Primary IPv6 DNS address is invalid.", false, false, adapter);
            }
            normalizedPrimaryV6 = parsedPrimaryV6.ToString();

            if (!string.IsNullOrWhiteSpace(secondaryIpv6))
            {
                if (!ValidationService.TryValidateIpv6(secondaryIpv6, out IPAddress? parsedSecondaryV6) || parsedSecondaryV6 is null)
                {
                    return new DnsApplyResult(false, "Secondary IPv6 DNS address is invalid.", false, false, adapter);
                }
                if (!string.Equals(parsedSecondaryV6.ToString(), normalizedPrimaryV6, StringComparison.OrdinalIgnoreCase))
                {
                    normalizedSecondaryV6 = parsedSecondaryV6.ToString();
                }
            }
        }

        DnsConfigurationSnapshot snapshot = CaptureSnapshot(adapter);
        bool usedIpv4OnlyFallback = false;

        try
        {
            await SetInterfaceDnsServersAsync(adapter.Name, "ipv4", normalizedPrimaryV4, normalizedSecondaryV4, cancellationToken)
                .ConfigureAwait(false);

            if (adapter.IsIpv6Enabled && !string.IsNullOrWhiteSpace(normalizedPrimaryV6))
            {
                try
                {
                    await SetInterfaceDnsServersAsync(adapter.Name, "ipv6", normalizedPrimaryV6, normalizedSecondaryV6, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch
                {
                    usedIpv4OnlyFallback = true;
                }
            }

            await FlushDnsCacheAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(600, cancellationToken).ConfigureAwait(false);

            NetworkAdapterInfo? refreshed = await FindAdapterByIndexAsync(adapter.InterfaceIndex, cancellationToken)
                .ConfigureAwait(false);

            bool appliedMatch = refreshed is not null &&
                refreshed.ActiveIpv4Dns.Contains(normalizedPrimaryV4, StringComparer.OrdinalIgnoreCase);

            bool dnsVerified = appliedMatch &&
                await VerifyDnsAndWebAsync(normalizedPrimaryV4, cancellationToken).ConfigureAwait(false);

            if (!dnsVerified)
            {
                await RestoreSnapshotAsync(adapter, snapshot, cancellationToken).ConfigureAwait(false);
                NetworkAdapterInfo? restored = await FindAdapterByIndexAsync(adapter.InterfaceIndex, cancellationToken)
                    .ConfigureAwait(false);
                return new DnsApplyResult(
                    false,
                    "Post-apply DNS or internet verification failed. Previous DNS settings were restored.",
                    true,
                    usedIpv4OnlyFallback,
                    restored);
            }

            return new DnsApplyResult(
                true,
                usedIpv4OnlyFallback
                    ? "IPv4 DNS applied and verified (IPv6 skipped on this adapter)."
                    : "DNS configuration applied and verified.",
                false,
                usedIpv4OnlyFallback,
                refreshed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await RestoreSnapshotAsync(adapter, snapshot, cancellationToken).ConfigureAwait(false);
            NetworkAdapterInfo? restored = await FindAdapterByIndexAsync(adapter.InterfaceIndex, cancellationToken)
                .ConfigureAwait(false);
            return new DnsApplyResult(
                false,
                $"Failed to apply DNS ({ex.Message}). Previous DNS settings were restored.",
                true,
                usedIpv4OnlyFallback,
                restored);
        }
    }

    public async Task<DnsApplyResult> ResetToDhcpAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await SetInterfaceDhcpAsync(adapter.Name, "ipv4", cancellationToken).ConfigureAwait(false);
            if (adapter.IsIpv6Enabled)
            {
                try
                {
                    await SetInterfaceDhcpAsync(adapter.Name, "ipv6", cancellationToken).ConfigureAwait(false);
                }
                catch {}
            }

            await FlushDnsCacheAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(600, cancellationToken).ConfigureAwait(false);

            NetworkAdapterInfo? refreshed = await FindAdapterByIndexAsync(adapter.InterfaceIndex, cancellationToken)
                .ConfigureAwait(false);
            bool online = await TestHttpsConnectivityAsync(cancellationToken).ConfigureAwait(false);

            string message = online
                ? "DNS reset to Automatic (DHCP) and connectivity verified."
                : "DNS reset to Automatic (DHCP), but internet check failed.";
            return new DnsApplyResult(true, message, false, false, refreshed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new DnsApplyResult(false, $"Failed to reset DNS to DHCP: {ex.Message}", false, false, adapter);
        }
    }

    public async Task<bool> TestHttpsConnectivityAsync(CancellationToken cancellationToken = default)
    {
        string[] endpoints =
        [
            "https://www.google.com/generate_204",
            "https://www.cloudflare.com/cdn-cgi/trace"
        ];

        foreach (string endpoint in endpoints)
        {
            try
            {
                using HttpResponseMessage response = await HttpProbeClient.GetAsync(endpoint, cancellationToken).ConfigureAwait(false);
                int code = (int)response.StatusCode;
                if (code is 200 or 204)
                {
                    return true;
                }
            }
            catch {}
        }

        return false;
    }

    private async Task<bool> VerifyDnsAndWebAsync(string dnsServerIp, CancellationToken cancellationToken)
    {
        bool dnsOk = false;
        foreach (string domain in new[] { "microsoft.com", "cloudflare.com" })
        {
            DnsSpeedTestResult probe = await _speedTestService.QueryUdpDnsAsync(
                "verify",
                "Verification",
                dnsServerIp,
                domain,
                2000,
                cancellationToken).ConfigureAwait(false);
            if (probe.IsReachable)
            {
                dnsOk = true;
                break;
            }
        }

        if (!dnsOk)
        {
            return false;
        }

        return await TestHttpsConnectivityAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RestoreSnapshotAsync(
        NetworkAdapterInfo adapter,
        DnsConfigurationSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            if (snapshot.WasStaticIpv4 && snapshot.PreviousIpv4Dns.Count > 0)
            {
                string? secV4 = snapshot.PreviousIpv4Dns.Count > 1 ? snapshot.PreviousIpv4Dns[1] : null;
                await SetInterfaceDnsServersAsync(adapter.Name, "ipv4", snapshot.PreviousIpv4Dns[0], secV4, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await SetInterfaceDhcpAsync(adapter.Name, "ipv4", cancellationToken).ConfigureAwait(false);
            }

            if (adapter.IsIpv6Enabled)
            {
                if (snapshot.WasStaticIpv6 && snapshot.PreviousIpv6Dns.Count > 0)
                {
                    string? secV6 = snapshot.PreviousIpv6Dns.Count > 1 ? snapshot.PreviousIpv6Dns[1] : null;
                    await SetInterfaceDnsServersAsync(adapter.Name, "ipv6", snapshot.PreviousIpv6Dns[0], secV6, cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    await SetInterfaceDhcpAsync(adapter.Name, "ipv6", cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch {}

        await FlushDnsCacheAsync(cancellationToken).ConfigureAwait(false);
    }

    private static DnsConfigurationSnapshot CaptureSnapshot(NetworkAdapterInfo adapter) =>
        new(
            WasStaticIpv4: adapter.IsStaticIpv4,
            PreviousIpv4Dns: adapter.ActiveIpv4Dns,
            WasStaticIpv6: adapter.IsStaticIpv6,
            PreviousIpv6Dns: adapter.ActiveIpv6Dns);

    private static async Task SetInterfaceDnsServersAsync(
        string adapterName,
        string family,
        string primary,
        string? secondary,
        CancellationToken cancellationToken)
    {
        string escapedName = adapterName.Replace("\"", "\\\"");
        string setArgs = $"interface {family} set dnsservers name=\"{escapedName}\" source=static address={primary} validate=no";
        (int exitCode, string stdOut, string stdErr) = await RunSilentProcessAsync("netsh.exe", setArgs, cancellationToken)
            .ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException(FormatProcessError(stdOut, stdErr, exitCode));
        }

        if (!string.IsNullOrWhiteSpace(secondary))
        {
            string addArgs = $"interface {family} add dnsservers name=\"{escapedName}\" address={secondary} index=2 validate=no";
            (int addExit, string addOut, string addErr) = await RunSilentProcessAsync("netsh.exe", addArgs, cancellationToken)
                .ConfigureAwait(false);
            if (addExit != 0)
            {
                throw new InvalidOperationException(FormatProcessError(addOut, addErr, addExit));
            }
        }
    }

    private static async Task SetInterfaceDhcpAsync(
        string adapterName,
        string family,
        CancellationToken cancellationToken)
    {
        string escapedName = adapterName.Replace("\"", "\\\"");
        string args = $"interface {family} set dnsservers name=\"{escapedName}\" source=dhcp";
        (int exitCode, string stdOut, string stdErr) = await RunSilentProcessAsync("netsh.exe", args, cancellationToken)
            .ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException(FormatProcessError(stdOut, stdErr, exitCode));
        }
    }

    private static string FormatProcessError(string stdOut, string stdErr, int exitCode)
    {
        string combined = string.IsNullOrWhiteSpace(stdErr) ? stdOut : stdErr;
        combined = combined.Trim();
        return string.IsNullOrWhiteSpace(combined)
            ? $"netsh exited with code {exitCode}"
            : combined;
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunSilentProcessAsync(
        string fileName,
        string arguments,
        CancellationToken cancellationToken)
    {
        ProcessStartInfo psi = new()
        {
            FileName = fileName,
            Arguments = arguments,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using Process process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Unable to start {fileName}");

        Task<string> outTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> errTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        return (process.ExitCode, await outTask.ConfigureAwait(false), await errTask.ConfigureAwait(false));
    }

    private async Task<NetworkAdapterInfo?> FindAdapterByIndexAsync(int interfaceIndex, CancellationToken cancellationToken)
    {
        IReadOnlyList<NetworkAdapterInfo> adapters = await GetActiveAdaptersAsync(cancellationToken).ConfigureAwait(false);
        return adapters.FirstOrDefault(a => a.InterfaceIndex == interfaceIndex);
    }

    private static IReadOnlyList<NetworkAdapterInfo> GetActiveAdaptersInternal()
    {
        Dictionary<int, int> defaultRouteMetrics = QueryIpv4DefaultRouteMetrics();
        Dictionary<int, bool> physicalFlags = QueryWmiPhysicalFlags();

        List<NetworkAdapterInfo> physicalCandidates = [];
        List<NetworkAdapterInfo> fallbackCandidates = [];
        List<(NetworkInterface Nic, int Metric)> activeVpnCandidates = [];

        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            IPInterfaceProperties ipProps = nic.GetIPProperties();
            int ifIndex = TryGetIpv4InterfaceIndex(ipProps) ?? TryGetIpv6InterfaceIndex(ipProps) ?? -1;
            if (ifIndex < 0)
            {
                continue;
            }

            bool hasDefaultRoute = defaultRouteMetrics.TryGetValue(ifIndex, out int routeMetric) ||
                ipProps.GatewayAddresses.Any(g => g.Address is not null && !IPAddress.IsLoopback(g.Address));
            int effectiveMetric = defaultRouteMetrics.TryGetValue(ifIndex, out routeMetric) ? routeMetric : 999999;

            bool isVirtualOrTunnel = IsVirtualOrVpnAdapter(nic, physicalFlags, ifIndex);
            bool isPhysical = !isVirtualOrTunnel;

            if (isVirtualOrTunnel && hasDefaultRoute)
            {
                activeVpnCandidates.Add((nic, effectiveMetric));
                continue;
            }

            NetworkAdapterInfo info = BuildAdapterInfo(nic, ipProps, ifIndex, isPhysical, isVirtualOrTunnel, hasDefaultRoute, effectiveMetric, false, null);
            if (isPhysical)
            {
                physicalCandidates.Add(info);
            }
            else
            {
                fallbackCandidates.Add(info);
            }
        }

        List<NetworkAdapterInfo> selectedPool = physicalCandidates.Count > 0 ? physicalCandidates : fallbackCandidates;
        selectedPool.Sort((a, b) =>
        {
            int routeCmp = b.HasDefaultRoute.CompareTo(a.HasDefaultRoute);
            if (routeCmp != 0) return routeCmp;
            int metricCmp = a.RouteMetric.CompareTo(b.RouteMetric);
            return metricCmp != 0 ? metricCmp : a.InterfaceIndex.CompareTo(b.InterfaceIndex);
        });

        int bestPhysicalMetric = selectedPool.Count > 0 && selectedPool[0].HasDefaultRoute
            ? selectedPool[0].RouteMetric
            : int.MaxValue;

        (NetworkInterface Nic, int Metric)? winningVpn = activeVpnCandidates
            .OrderBy(v => v.Metric)
            .Cast<(NetworkInterface Nic, int Metric)?>()
            .FirstOrDefault();

        bool vpnActive = winningVpn is not null && winningVpn.Value.Metric <= bestPhysicalMetric;
        string? vpnWarning = vpnActive
            ? $"Virtual/VPN adapter '{winningVpn!.Value.Nic.Name}' is active and may override physical adapter DNS."
            : null;

        if (!vpnActive)
        {
            return selectedPool;
        }

        return selectedPool
            .Select(item => item with { IsVpnActive = true, VpnWarning = vpnWarning })
            .ToList();
    }

    private static NetworkAdapterInfo BuildAdapterInfo(
        NetworkInterface nic,
        IPInterfaceProperties ipProps,
        int ifIndex,
        bool isPhysical,
        bool isVirtual,
        bool hasDefaultRoute,
        int routeMetric,
        bool isVpnActive,
        string? vpnWarning)
    {
        List<string> activeV4 = [];
        List<string> activeV6 = [];
        foreach (IPAddress dns in ipProps.DnsAddresses)
        {
            if (dns.AddressFamily == AddressFamily.InterNetwork)
            {
                activeV4.Add(dns.ToString());
            }
            else if (dns.AddressFamily == AddressFamily.InterNetworkV6 && !dns.IsIPv6SiteLocal)
            {
                activeV6.Add(dns.ToString());
            }
        }

        (bool isStaticV4, string? dhcpV4) = ReadInterfaceRegistryDns(
            $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{nic.Id}",
            activeV4);
        if (dhcpV4 is null)
        {
            foreach (GatewayIPAddressInformation gw in ipProps.GatewayAddresses)
            {
                if (gw.Address.AddressFamily == AddressFamily.InterNetwork &&
                    ValidationService.IsValidIpv4(gw.Address.ToString()))
                {
                    dhcpV4 = gw.Address.ToString();
                    break;
                }
            }
        }
        (bool isStaticV6, _) = ReadInterfaceRegistryDns(
            $@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{nic.Id}",
            activeV6);

        DnsPreset? matched = DnsPresets.FindMatchingPreset(activeV4.Concat(activeV6));
        bool ipv6Supported = nic.Supports(NetworkInterfaceComponent.IPv6);

        return new NetworkAdapterInfo(
            InterfaceIndex: ifIndex,
            InterfaceGuid: nic.Id,
            Name: nic.Name,
            Description: nic.Description,
            IsUp: nic.OperationalStatus == OperationalStatus.Up,
            IsPhysical: isPhysical,
            IsVirtual: isVirtual,
            HasDefaultRoute: hasDefaultRoute,
            RouteMetric: routeMetric,
            IsIpv6Enabled: ipv6Supported,
            IsStaticIpv4: isStaticV4,
            IsStaticIpv6: isStaticV6,
            ActiveIpv4Dns: activeV4,
            ActiveIpv6Dns: activeV6,
            DhcpDefaultIpv4Dns: dhcpV4,
            IsVpnActive: isVpnActive,
            VpnWarning: vpnWarning,
            MatchedPreset: matched);
    }

    private static (bool IsStatic, string? DhcpPrimaryIpv4) ReadInterfaceRegistryDns(
        string subKeyPath,
        IReadOnlyList<string> activeAddresses)
    {
        bool isStatic = false;
        string? dhcpPrimary = null;

        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKeyPath);
            if (key is not null)
            {
                string? nameServer = key.GetValue("NameServer") as string;
                isStatic = !string.IsNullOrWhiteSpace(nameServer);

                string? rawDhcp = key.GetValue("DhcpNameServer") as string;
                if (!string.IsNullOrWhiteSpace(rawDhcp))
                {
                    foreach (string token in rawDhcp.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (ValidationService.TryValidateIpv4(token, out IPAddress? parsed) && parsed is not null)
                        {
                            dhcpPrimary = parsed.ToString();
                            break;
                        }
                    }
                }
            }
        }
        catch {}

        if (!isStatic && dhcpPrimary is null && activeAddresses.Count > 0)
        {
            foreach (string addr in activeAddresses)
            {
                if (ValidationService.TryValidateIpv4(addr, out IPAddress? parsed) && parsed is not null)
                {
                    dhcpPrimary = parsed.ToString();
                    break;
                }
            }
        }

        return (isStatic, dhcpPrimary);
    }

    private static Dictionary<int, int> QueryIpv4DefaultRouteMetrics()
    {
        Dictionary<int, int> metrics = [];
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT InterfaceIndex, Metric1 FROM Win32_IP4RouteTable WHERE Destination='0.0.0.0'");
            foreach (ManagementObject obj in searcher.Get())
            {
                using (obj)
                {
                    int ifIndex = Convert.ToInt32(obj["InterfaceIndex"]);
                    int metric = Convert.ToInt32(obj["Metric1"]);
                    if (!metrics.TryGetValue(ifIndex, out int existing) || metric < existing)
                    {
                        metrics[ifIndex] = metric;
                    }
                }
            }
        }
        catch {}

        return metrics;
    }

    private static Dictionary<int, bool> QueryWmiPhysicalFlags()
    {
        Dictionary<int, bool> flags = [];
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT InterfaceIndex, PhysicalAdapter FROM Win32_NetworkAdapter WHERE NetConnectionStatus = 2");
            foreach (ManagementObject obj in searcher.Get())
            {
                using (obj)
                {
                    if (obj["InterfaceIndex"] is null || obj["PhysicalAdapter"] is null)
                    {
                        continue;
                    }

                    int ifIndex = Convert.ToInt32(obj["InterfaceIndex"]);
                    bool physical = Convert.ToBoolean(obj["PhysicalAdapter"]);
                    flags[ifIndex] = physical;
                }
            }
        }
        catch {}

        return flags;
    }

    private static bool IsVirtualOrVpnAdapter(NetworkInterface nic, Dictionary<int, bool> physicalFlags, int ifIndex)
    {
        if (nic.NetworkInterfaceType is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
        {
            return true;
        }

        string combined = $"{nic.Name} {nic.Description}".ToLowerInvariant();
        if (VpnKeywords.Any(combined.Contains) ||
            combined.Contains("hyper-v") ||
            combined.Contains("vmware") ||
            combined.Contains("virtualbox") ||
            combined.Contains("vethernet"))
        {
            return true;
        }

        return physicalFlags.TryGetValue(ifIndex, out bool isPhysical) && !isPhysical;
    }

    private static int? TryGetIpv4InterfaceIndex(IPInterfaceProperties ipProps)
    {
        try
        {
            return ipProps.GetIPv4Properties().Index;
        }
        catch
        {
            return null;
        }
    }

    private static int? TryGetIpv6InterfaceIndex(IPInterfaceProperties ipProps)
    {
        try
        {
            return ipProps.GetIPv6Properties().Index;
        }
        catch
        {
            return null;
        }
    }
}
