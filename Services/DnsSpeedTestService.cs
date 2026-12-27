using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using DnsSwitcher.Models;

namespace DnsSwitcher.Services;

public sealed class DnsSpeedTestService
{
    public const int DefaultTimeoutMs = 500;
    private const int WakeUpTimeoutMs = 300;
    private const int OverallBudgetMs = 4000;
    private const int DnsPort = 53;
    private const string WarmUpServerIp = "1.1.1.1";
    private const int RoundCount = 3;
    private const int InterPacketDelayMs = 15;

    private static readonly string[] ProbeDomains =
    [
        "microsoft.com",
        "cloudflare.com",
        "example.com"
    ];

    public async Task<IReadOnlyList<DnsSpeedTestResult>> BenchmarkAllAsync(
        IEnumerable<DnsPreset> presets,
        IProgress<DnsSpeedTestResult>? progress = null,
        string? dhcpDefaultIpv4 = null,
        string? customStaticIpv4 = null,
        CancellationToken cancellationToken = default)
    {
        List<(string Id, string Name, string? ServerIp)> allTargets = [];

        foreach (DnsPreset preset in presets)
        {
            if (preset.Kind != DnsPresetKind.Preset || string.IsNullOrWhiteSpace(preset.PrimaryIpv4))
            {
                continue;
            }
            allTargets.Add((preset.Id, preset.Name, preset.PrimaryIpv4));
        }

        if (!string.IsNullOrWhiteSpace(customStaticIpv4))
        {
            allTargets.Add((DnsPresets.CustomOption.Id, $"Custom DNS ({customStaticIpv4})", customStaticIpv4));
        }
        else
        {
            DnsSpeedTestResult noCustom = new(DnsPresets.CustomOption.Id, DnsPresets.CustomOption.Name, null, false, 0, "Not configured");
            progress?.Report(noCustom);
            allTargets.Add((noCustom.Id, noCustom.Name, null));
        }

        if (!string.IsNullOrWhiteSpace(dhcpDefaultIpv4))
        {
            allTargets.Add((DnsPresets.AutomaticDhcpOption.Id, $"Automatic (DHCP / {dhcpDefaultIpv4})", dhcpDefaultIpv4));
        }
        else
        {
            DnsSpeedTestResult noDhcp = new(DnsPresets.AutomaticDhcpOption.Id, DnsPresets.AutomaticDhcpOption.Name, null, false, 0, "No DHCP/gateway IP");
            progress?.Report(noDhcp);
            allTargets.Add((noDhcp.Id, noDhcp.Name, null));
        }

        List<(string Id, string Name, string ServerIp)> targets = allTargets
            .Where(t => !string.IsNullOrWhiteSpace(t.ServerIp))
            .Select(t => (t.Id, t.Name, t.ServerIp!))
            .ToList();

        using CancellationTokenSource overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        overallCts.CancelAfter(OverallBudgetMs);
        CancellationToken token = overallCts.Token;

        Dictionary<string, int> bestLatencyById = [];
        Dictionary<string, DnsSpeedTestResult> lastFailureById = [];

        try
        {
            await QueryUdpDnsAsync("warmup", "WarmUp", WarmUpServerIp, ProbeDomains[0], WakeUpTimeoutMs, token)
                .ConfigureAwait(false);

            bool sentAnyPacket = false;
            for (int round = 0; round < RoundCount; round++)
            {
                string probeDomain = ProbeDomains[round % ProbeDomains.Length];
                bool isFinalRound = round == RoundCount - 1;

                foreach ((string id, string name, string serverIp) in targets)
                {
                    token.ThrowIfCancellationRequested();

                    if (sentAnyPacket)
                    {
                        await Task.Delay(InterPacketDelayMs, token).ConfigureAwait(false);
                    }
                    sentAnyPacket = true;

                    DnsSpeedTestResult attempt = await QueryUdpDnsAsync(
                        id,
                        name,
                        serverIp,
                        probeDomain,
                        DefaultTimeoutMs,
                        token).ConfigureAwait(false);

                    if (attempt.IsReachable)
                    {
                        if (!bestLatencyById.TryGetValue(id, out int existingBest) || attempt.LatencyMs < existingBest)
                        {
                            bestLatencyById[id] = attempt.LatencyMs;
                            progress?.Report(new DnsSpeedTestResult(id, name, serverIp, true, attempt.LatencyMs, null));
                        }
                    }
                    else
                    {
                        lastFailureById[id] = attempt;
                        if (isFinalRound && !bestLatencyById.ContainsKey(id))
                        {
                            progress?.Report(attempt);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            foreach ((string id, string name, string serverIp) in targets)
            {
                if (!bestLatencyById.ContainsKey(id))
                {
                    DnsSpeedTestResult fallback = lastFailureById.TryGetValue(id, out DnsSpeedTestResult? failure)
                        ? failure
                        : new DnsSpeedTestResult(id, name, serverIp, false, DefaultTimeoutMs, "Timed out");
                    lastFailureById[id] = fallback;
                    progress?.Report(fallback);
                }
            }
        }

        List<DnsSpeedTestResult> finalResults = new(allTargets.Count);
        foreach ((string id, string name, string? serverIp) in allTargets)
        {
            if (string.IsNullOrWhiteSpace(serverIp))
            {
                finalResults.Add(new DnsSpeedTestResult(id, name, null, false, 0, "Not configured"));
            }
            else if (bestLatencyById.TryGetValue(id, out int bestMs))
            {
                finalResults.Add(new DnsSpeedTestResult(id, name, serverIp, true, bestMs, null));
            }
            else if (lastFailureById.TryGetValue(id, out DnsSpeedTestResult? failure))
            {
                finalResults.Add(failure);
            }
            else
            {
                finalResults.Add(new DnsSpeedTestResult(id, name, serverIp, false, DefaultTimeoutMs, "Timed out"));
            }
        }

        return finalResults;
    }

    public async Task<DnsSpeedTestResult> QueryUdpDnsAsync(
        string id,
        string name,
        string serverIp,
        string domain = "microsoft.com",
        int timeoutMs = DefaultTimeoutMs,
        CancellationToken cancellationToken = default)
    {
        if (!IPAddress.TryParse(serverIp.Trim(), out IPAddress? targetAddress))
        {
            return new DnsSpeedTestResult(id, name, serverIp, false, 0, "Invalid server IP");
        }

        ushort txId = (ushort)RandomNumberGenerator.GetInt32(1, ushort.MaxValue);
        byte[] packet = BuildDnsQueryPacket(txId, domain);

        using UdpClient client = new(targetAddress.AddressFamily);
        using CancellationTokenSource timeoutCts = new(timeoutMs);
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        Stopwatch sw = Stopwatch.StartNew();
        try
        {
            client.Connect(targetAddress, DnsPort);
            await client.SendAsync(packet, linkedCts.Token).ConfigureAwait(false);
            UdpReceiveResult response = await client.ReceiveAsync(linkedCts.Token).ConfigureAwait(false);
            sw.Stop();

            if (!IsValidDnsResponse(response.Buffer, txId, out string? dnsError))
            {
                return new DnsSpeedTestResult(id, name, serverIp, false, (int)sw.ElapsedMilliseconds, dnsError);
            }

            return new DnsSpeedTestResult(id, name, serverIp, true, (int)sw.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            sw.Stop();
            return new DnsSpeedTestResult(id, name, serverIp, false, timeoutMs, "Timed out");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new DnsSpeedTestResult(id, name, serverIp, false, (int)sw.ElapsedMilliseconds, ex.Message);
        }
    }

    private static byte[] BuildDnsQueryPacket(ushort transactionId, string domain)
    {
        using MemoryStream stream = new();
        WriteUInt16BigEndian(stream, transactionId);
        WriteUInt16BigEndian(stream, 0x0100);
        WriteUInt16BigEndian(stream, 1);
        WriteUInt16BigEndian(stream, 0);
        WriteUInt16BigEndian(stream, 0);
        WriteUInt16BigEndian(stream, 0);

        foreach (string label in domain.Trim('.').Split('.'))
        {
            byte[] bytes = Encoding.ASCII.GetBytes(label);
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }
        stream.WriteByte(0);

        WriteUInt16BigEndian(stream, 1);
        WriteUInt16BigEndian(stream, 1);
        return stream.ToArray();
    }

    private static void WriteUInt16BigEndian(Stream stream, ushort value)
    {
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)(value & 0xFF));
    }

    private static bool IsValidDnsResponse(byte[] buffer, ushort expectedTxId, out string? error)
    {
        error = null;
        if (buffer.Length < 12)
        {
            error = "Malformed DNS response";
            return false;
        }

        ushort responseTxId = (ushort)((buffer[0] << 8) | buffer[1]);
        if (responseTxId != expectedTxId)
        {
            error = "Mismatched DNS transaction ID";
            return false;
        }

        bool isResponse = (buffer[2] & 0x80) != 0;
        int rcode = buffer[3] & 0x0F;
        if (!isResponse)
        {
            error = "Invalid DNS response flag";
            return false;
        }

        if (rcode != 0)
        {
            error = $"DNS server returned RCODE {rcode}";
            return false;
        }

        return true;
    }
}
