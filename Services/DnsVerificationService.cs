using System.Net;
using System.Net.Http;
using DnsSwitcher.Models;

namespace DnsSwitcher.Services;

public sealed class DnsVerificationService
{
    private static readonly HttpClient VerificationHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(3)
    };

    private readonly DnsService _dnsService;
    private readonly DnsSpeedTestService _speedTestService;

    public DnsVerificationService(DnsService? dnsService = null, DnsSpeedTestService? speedTestService = null)
    {
        _speedTestService = speedTestService ?? new DnsSpeedTestService();
        _dnsService = dnsService ?? new DnsService(_speedTestService);
    }

    public async Task<DnsVerificationReport> VerifyAsync(
        NetworkAdapterInfo? adapter,
        CancellationToken cancellationToken = default)
    {
        bool isDoHActive = false;
        string? primaryResolver = null;

        if (adapter is not null)
        {
            if (adapter.IsAllAdaptersOption)
            {
                IReadOnlyList<NetworkAdapterInfo> all = await _dnsService.GetActiveAdaptersAsync(cancellationToken).ConfigureAwait(false);
                NetworkAdapterInfo? primary = all.FirstOrDefault();
                if (primary is not null)
                {
                    primaryResolver = primary.ActiveIpv4Dns.FirstOrDefault();
                    isDoHActive = DnsService.IsInterfaceDoHActive(primary.InterfaceGuid, primary.ActiveIpv4Dns);
                }
            }
            else
            {
                primaryResolver = adapter.ActiveIpv4Dns.FirstOrDefault();
                isDoHActive = DnsService.IsInterfaceDoHActive(adapter.InterfaceGuid, adapter.ActiveIpv4Dns);
            }
        }

        Task<(bool Reachable, string? Info)> httpTask = ProbeCloudflareTraceAsync(cancellationToken);
        Task<bool> dnsTask = ProbeDnsResolutionAsync(primaryResolver, cancellationToken);

        await Task.WhenAll(httpTask, dnsTask).ConfigureAwait(false);
        (bool isReachable, string? traceInfo) = await httpTask.ConfigureAwait(false);
        bool isDnsResolved = await dnsTask.ConfigureAwait(false);

        string encryptionText = isDoHActive ? "DoH Encrypted (Active)" : "Standard UDP/53";
        string summary = (isReachable, isDnsResolved) switch
        {
            (true, true) => $"Online • DNS OK • {encryptionText}" + (string.IsNullOrWhiteSpace(traceInfo) ? string.Empty : $" ({traceInfo})"),
            (true, false) => $"HTTP OK, but DNS resolution failed • {encryptionText}",
            (false, true) => $"DNS resolved, but HTTPS probe timed out • {encryptionText}",
            _ => "No internet or DNS connectivity detected"
        };

        return new DnsVerificationReport(
            IsReachable: isReachable,
            IsDnsResolved: isDnsResolved,
            IsDoHActive: isDoHActive,
            ResolverEndpoint: primaryResolver,
            DetectedLocationOrIsp: traceInfo,
            Summary: summary);
    }

    private static async Task<(bool Reachable, string? Info)> ProbeCloudflareTraceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await VerificationHttpClient
                .GetAsync("https://1.1.1.1/cdn-cgi/trace", cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return (false, null);
            }

            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            string? ip = null;
            string? loc = null;
            string? colo = null;

            foreach (string line in body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("ip=", StringComparison.Ordinal))
                {
                    ip = line[3..].Trim();
                }
                else if (line.StartsWith("loc=", StringComparison.Ordinal))
                {
                    loc = line[4..].Trim();
                }
                else if (line.StartsWith("colo=", StringComparison.Ordinal))
                {
                    colo = line[5..].Trim();
                }
            }

            string? info = (loc, colo, ip) switch
            {
                ({ Length: > 0 } l, { Length: > 0 } c, { Length: > 0 } addr) => $"{l}/{c} • {addr}",
                ({ Length: > 0 } l, _, { Length: > 0 } addr) => $"{l} • {addr}",
                (_, _, { Length: > 0 } addr) => addr,
                _ => null
            };
            return (true, info);
        }
        catch
        {
            return (false, null);
        }
    }

    private async Task<bool> ProbeDnsResolutionAsync(string? resolverIp, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(resolverIp))
        {
            DnsSpeedTestResult result = await _speedTestService
                .QueryUdpDnsAsync("verify-check", "Verification", resolverIp, "cloudflare.com", 1500, cancellationToken)
                .ConfigureAwait(false);
            if (result.IsReachable)
            {
                return true;
            }
        }

        try
        {
            using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(2500);
            IPAddress[] addresses = await Dns.GetHostAddressesAsync("cloudflare.com", cts.Token).ConfigureAwait(false);
            return addresses.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
