using System.Windows.Media;
using DnsSwitcher.Models;

namespace DnsSwitcher.ViewModels;

public sealed class DnsPresetItemViewModel : ObservableObject
{
    private static readonly SolidColorBrush NeutralFg = CreateFrozenBrush(148, 163, 184);
    private static readonly SolidColorBrush NeutralBg = CreateFrozenBrush(34, 39, 51);
    private static readonly SolidColorBrush NeutralBorder = CreateFrozenBrush(46, 52, 66);

    private static readonly SolidColorBrush FastFg = CreateFrozenBrush(74, 222, 128);
    private static readonly SolidColorBrush FastBg = CreateFrozenBrush(19, 43, 30);
    private static readonly SolidColorBrush FastBorder = CreateFrozenBrush(37, 90, 59);

    private static readonly SolidColorBrush MediumFg = CreateFrozenBrush(250, 204, 21);
    private static readonly SolidColorBrush MediumBg = CreateFrozenBrush(43, 36, 16);
    private static readonly SolidColorBrush MediumBorder = CreateFrozenBrush(102, 80, 24);

    private static readonly SolidColorBrush SlowFg = CreateFrozenBrush(248, 113, 113);
    private static readonly SolidColorBrush SlowBg = CreateFrozenBrush(44, 22, 26);
    private static readonly SolidColorBrush SlowBorder = CreateFrozenBrush(107, 39, 48);

    private string _subtitleText;
    private string _latencyText = "-- ms";
    private SolidColorBrush _latencyForeground = NeutralFg;
    private SolidColorBrush _latencyBackground = NeutralBg;
    private SolidColorBrush _latencyBorderBrush = NeutralBorder;
    private bool _isActiveOnAdapter;

    public DnsPresetItemViewModel(DnsPreset preset)
    {
        Preset = preset;
        AccentBrush = CreateFrozenBrush(preset.AccentR, preset.AccentG, preset.AccentB);
        AccentTintBrush = CreateFrozenAlphaBrush(26, preset.AccentR, preset.AccentG, preset.AccentB);
        _subtitleText = BuildDefaultSubtitle(preset, null);
    }

    public DnsPreset Preset { get; }
    public string Id => Preset.Id;
    public string Name => Preset.Name;
    public DnsPresetKind Kind => Preset.Kind;
    public SolidColorBrush AccentBrush { get; }
    public SolidColorBrush AccentTintBrush { get; }

    public string SubtitleText
    {
        get => _subtitleText;
        private set => SetProperty(ref _subtitleText, value);
    }

    public string LatencyText
    {
        get => _latencyText;
        private set => SetProperty(ref _latencyText, value);
    }

    public SolidColorBrush LatencyForeground
    {
        get => _latencyForeground;
        private set => SetProperty(ref _latencyForeground, value);
    }

    public SolidColorBrush LatencyBackground
    {
        get => _latencyBackground;
        private set => SetProperty(ref _latencyBackground, value);
    }

    public SolidColorBrush LatencyBorderBrush
    {
        get => _latencyBorderBrush;
        private set => SetProperty(ref _latencyBorderBrush, value);
    }

    public bool IsActiveOnAdapter
    {
        get => _isActiveOnAdapter;
        set => SetProperty(ref _isActiveOnAdapter, value);
    }

    public void UpdateDhcpSubtitle(string? dhcpIp) =>
        SubtitleText = BuildDefaultSubtitle(Preset, dhcpIp);

    public void SetLatencyPending() => SetNeutralLatency("...");

    public void ResetLatency() => SetNeutralLatency("-- ms");

    public void SetLatencyNotAvailable() => SetNeutralLatency("N/A");

    private void SetNeutralLatency(string text)
    {
        LatencyText = text;
        LatencyForeground = NeutralFg;
        LatencyBackground = NeutralBg;
        LatencyBorderBrush = NeutralBorder;
    }

    public void ApplySpeedResult(DnsSpeedTestResult result)
    {
        if (string.IsNullOrWhiteSpace(result.ServerIp))
        {
            LatencyText = "N/A";
            LatencyForeground = NeutralFg;
            LatencyBackground = NeutralBg;
            LatencyBorderBrush = NeutralBorder;
            return;
        }

        if (!result.IsReachable)
        {
            LatencyText = result.ErrorMessage == "Timed out" ? "Timeout" : "Failed";
            LatencyForeground = SlowFg;
            LatencyBackground = SlowBg;
            LatencyBorderBrush = SlowBorder;
            return;
        }

        LatencyText = $"{result.LatencyMs} ms";
        if (result.LatencyMs < 40)
        {
            LatencyForeground = FastFg;
            LatencyBackground = FastBg;
            LatencyBorderBrush = FastBorder;
        }
        else if (result.LatencyMs <= 100)
        {
            LatencyForeground = MediumFg;
            LatencyBackground = MediumBg;
            LatencyBorderBrush = MediumBorder;
        }
        else
        {
            LatencyForeground = SlowFg;
            LatencyBackground = SlowBg;
            LatencyBorderBrush = SlowBorder;
        }
    }

    private static string BuildDefaultSubtitle(DnsPreset preset, string? dhcpIp) =>
        preset.Kind switch
        {
            DnsPresetKind.Preset => $"{preset.PrimaryIpv4}  •  {preset.Description}",
            DnsPresetKind.AutomaticDhcp when !string.IsNullOrWhiteSpace(dhcpIp) => $"{dhcpIp}  •  {preset.Description}",
            _ => preset.Description
        };

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
    {
        SolidColorBrush brush = new(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush CreateFrozenAlphaBrush(byte a, byte r, byte g, byte b)
    {
        SolidColorBrush brush = new(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
