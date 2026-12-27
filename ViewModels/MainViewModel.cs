using System.Collections.ObjectModel;
using System.Windows.Media;
using DnsSwitcher.Models;
using DnsSwitcher.Services;
using Wpf.Ui.Controls;

namespace DnsSwitcher.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private enum StatusTone
    {
        Info,
        Success,
        Warning,
        Error
    }

    private static readonly SolidColorBrush InfoBg = CreateBrush(26, 29, 36);
    private static readonly SolidColorBrush InfoBorder = CreateBrush(43, 48, 60);
    private static readonly SolidColorBrush InfoFg = CreateBrush(203, 213, 225);

    private static readonly SolidColorBrush SuccessBg = CreateBrush(19, 43, 30);
    private static readonly SolidColorBrush SuccessBorder = CreateBrush(37, 90, 59);
    private static readonly SolidColorBrush SuccessFg = CreateBrush(74, 222, 128);

    private static readonly SolidColorBrush WarnBg = CreateBrush(42, 33, 17);
    private static readonly SolidColorBrush WarnBorder = CreateBrush(120, 83, 20);
    private static readonly SolidColorBrush WarnFg = CreateBrush(250, 204, 21);

    private static readonly SolidColorBrush ErrorBg = CreateBrush(44, 22, 26);
    private static readonly SolidColorBrush ErrorBorder = CreateBrush(127, 29, 29);
    private static readonly SolidColorBrush ErrorFg = CreateBrush(248, 113, 113);

    private readonly DnsSpeedTestService _speedTestService;
    private readonly DnsService _dnsService;
    private readonly DnsVerificationService _verificationService;
    private readonly StartupService _startupService;
    private readonly List<DnsPresetItemViewModel> _defaultPresetOrder = [];

    private NetworkAdapterInfo? _selectedAdapter;
    private DnsPresetItemViewModel? _selectedPreset;
    private string _customPrimaryIpv4 = string.Empty;
    private string _customSecondaryIpv4 = string.Empty;
    private string _customPrimaryIpv6 = string.Empty;
    private string _customSecondaryIpv6 = string.Empty;
    private string _customValidationMessage = "Enter a valid Primary IPv4 DNS address.";
    private bool _isCustomInputValid;
    private SolidColorBrush _customValidationForeground = InfoFg;
    private bool _isBusy;
    private bool _isBenchmarking;
    private bool _isCheckingLeak;
    private bool _minimizeToTray = true;
    private bool _enableDoH = DnsService.IsWindows11OrLater;
    private bool _startWithWindows;
    private bool _suppressStartupSync;
    private bool _hasLeakStatus;
    private string _leakStatusText = string.Empty;
    private SolidColorBrush _leakStatusBackground = InfoBg;
    private SolidColorBrush _leakStatusBorderBrush = InfoBorder;
    private SolidColorBrush _leakStatusForeground = InfoFg;
    private string _statusMessage = "Detecting active network adapter...";
    private SolidColorBrush _statusBackground = InfoBg;
    private SolidColorBrush _statusBorderBrush = InfoBorder;
    private SolidColorBrush _statusForeground = InfoFg;
    private SymbolRegular _statusSymbol = SymbolRegular.GlobeShield20;

    public MainViewModel()
    {
        _speedTestService = new DnsSpeedTestService();
        _dnsService = new DnsService(_speedTestService);
        _verificationService = new DnsVerificationService(_dnsService, _speedTestService);
        _startupService = new StartupService();

        foreach (DnsPreset preset in DnsPresets.AllOptions)
        {
            DnsPresetItemViewModel item = new(preset);
            _defaultPresetOrder.Add(item);
            Presets.Add(item);
        }

        IsElevated = PrivilegeService.IsElevated();
        ElevationStatus = IsElevated ? "Admin" : "Standard";

        RefreshCommand = new AsyncRelayCommand(RefreshAdaptersAsync, () => !IsBusy);
        BenchmarkAllCommand = new AsyncRelayCommand(BenchmarkAllAsync, () => !IsBusy && !IsBenchmarking);
        CheckLeakCommand = new AsyncRelayCommand(CheckLeakAsync, () => !IsBusy && !IsCheckingLeak && SelectedAdapter is not null);
        ApplyCommand = new AsyncRelayCommand(ApplySelectedAsync, () => CanApply);
        ResetDhcpCommand = new AsyncRelayCommand(ResetToDhcpAsync, () => !IsBusy && SelectedAdapter is not null);
    }

    public event EventHandler? RequestScrollToTop;

    public string Title => "DNS Switcher";
    public bool IsElevated { get; }
    public bool IsWindows11OrLater => DnsService.IsWindows11OrLater;
    public string ElevationStatus { get; }
    public ObservableCollection<NetworkAdapterInfo> Adapters { get; } = [];
    public ObservableCollection<DnsPresetItemViewModel> Presets { get; } = [];

    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand BenchmarkAllCommand { get; }
    public AsyncRelayCommand CheckLeakCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }
    public AsyncRelayCommand ResetDhcpCommand { get; }

    public NetworkAdapterInfo? SelectedAdapter
    {
        get => _selectedAdapter;
        set
        {
            if (SetProperty(ref _selectedAdapter, value))
            {
                OnAdapterChanged();
            }
        }
    }

    public DnsPresetItemViewModel? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (SetProperty(ref _selectedPreset, value))
            {
                OnPropertyChanged(nameof(IsCustomSelected));
                ValidateCustomInputs();
                ApplyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsCustomSelected => SelectedPreset?.Kind == DnsPresetKind.Custom;
    public bool HasAdapters => Adapters.Count > 0;
    public bool HasMultipleAdapters => Adapters.Count > 1;
    public string AdapterName => SelectedAdapter?.Name ?? "No Active Adapter";
    public string AdapterDescription => SelectedAdapter?.Description ?? "Connect to Wi-Fi or Ethernet and click Refresh.";
    public bool IsVpnActive => SelectedAdapter?.IsVpnActive ?? false;
    public string VpnWarning => SelectedAdapter?.VpnWarning ?? string.Empty;
    public bool IsAdapterIpv6Enabled => SelectedAdapter?.IsIpv6Enabled ?? false;

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set => SetProperty(ref _minimizeToTray, value);
    }

    public bool EnableDoH
    {
        get => _enableDoH;
        set => SetProperty(ref _enableDoH, value);
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (SetProperty(ref _startWithWindows, value) && !_suppressStartupSync)
            {
                _ = ToggleStartWithWindowsAsync(value);
            }
        }
    }

    public bool HasLeakStatus
    {
        get => _hasLeakStatus;
        private set => SetProperty(ref _hasLeakStatus, value);
    }

    public string LeakStatusText
    {
        get => _leakStatusText;
        private set => SetProperty(ref _leakStatusText, value);
    }

    public SolidColorBrush LeakStatusBackground
    {
        get => _leakStatusBackground;
        private set => SetProperty(ref _leakStatusBackground, value);
    }

    public SolidColorBrush LeakStatusBorderBrush
    {
        get => _leakStatusBorderBrush;
        private set => SetProperty(ref _leakStatusBorderBrush, value);
    }

    public SolidColorBrush LeakStatusForeground
    {
        get => _leakStatusForeground;
        private set => SetProperty(ref _leakStatusForeground, value);
    }

    public string? ActiveModeId => SelectedAdapter switch
    {
        null => null,
        { MatchedPreset: not null } => SelectedAdapter.MatchedPreset.Id,
        { IsStaticIpv4: true } => DnsPresets.CustomOption.Id,
        _ => DnsPresets.AutomaticDhcpOption.Id
    };

    public string ActiveDnsDisplay
    {
        get
        {
            if (SelectedAdapter is null)
            {
                return "--";
            }

            string ipv4 = SelectedAdapter.ActiveIpv4Dns.Count > 0
                ? string.Join(", ", SelectedAdapter.ActiveIpv4Dns)
                : "None";

            string modeLabel = SelectedAdapter.MatchedPreset is not null
                ? SelectedAdapter.MatchedPreset.Name
                : SelectedAdapter.IsStaticIpv4
                    ? "Custom Static DNS"
                    : "Automatic (DHCP)";

            return SelectedAdapter.ActiveIpv4Dns.Count > 0
                ? $"{modeLabel} ({ipv4})"
                : modeLabel;
        }
    }

    public string ActiveIpv6Display
    {
        get
        {
            if (SelectedAdapter is null)
            {
                return "--";
            }
            if (!SelectedAdapter.IsIpv6Enabled)
            {
                return "IPv6 disabled on adapter";
            }
            return SelectedAdapter.ActiveIpv6Dns.Count > 0
                ? string.Join(", ", SelectedAdapter.ActiveIpv6Dns)
                : "Automatic (DHCP)";
        }
    }

    public string CustomPrimaryIpv4
    {
        get => _customPrimaryIpv4;
        set
        {
            if (SetProperty(ref _customPrimaryIpv4, value))
            {
                ValidateCustomInputs();
            }
        }
    }

    public string CustomSecondaryIpv4
    {
        get => _customSecondaryIpv4;
        set
        {
            if (SetProperty(ref _customSecondaryIpv4, value))
            {
                ValidateCustomInputs();
            }
        }
    }

    public string CustomPrimaryIpv6
    {
        get => _customPrimaryIpv6;
        set
        {
            if (SetProperty(ref _customPrimaryIpv6, value))
            {
                ValidateCustomInputs();
            }
        }
    }

    public string CustomSecondaryIpv6
    {
        get => _customSecondaryIpv6;
        set
        {
            if (SetProperty(ref _customSecondaryIpv6, value))
            {
                ValidateCustomInputs();
            }
        }
    }

    public string CustomValidationMessage
    {
        get => _customValidationMessage;
        private set => SetProperty(ref _customValidationMessage, value);
    }

    public SolidColorBrush CustomValidationForeground
    {
        get => _customValidationForeground;
        private set => SetProperty(ref _customValidationForeground, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsOperationActive));
                OnPropertyChanged(nameof(CanApply));
                RefreshCommand.RaiseCanExecuteChanged();
                BenchmarkAllCommand.RaiseCanExecuteChanged();
                CheckLeakCommand.RaiseCanExecuteChanged();
                ApplyCommand.RaiseCanExecuteChanged();
                ResetDhcpCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsCheckingLeak
    {
        get => _isCheckingLeak;
        private set
        {
            if (SetProperty(ref _isCheckingLeak, value))
            {
                OnPropertyChanged(nameof(IsOperationActive));
                CheckLeakCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsBenchmarking
    {
        get => _isBenchmarking;
        private set
        {
            if (SetProperty(ref _isBenchmarking, value))
            {
                OnPropertyChanged(nameof(IsOperationActive));
                BenchmarkAllCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsOperationActive => IsBusy || IsBenchmarking || IsCheckingLeak;

    public bool CanApply =>
        !IsBusy &&
        SelectedAdapter is not null &&
        SelectedPreset is not null &&
        (SelectedPreset.Kind != DnsPresetKind.Custom || _isCustomInputValid);

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public SolidColorBrush StatusBackground
    {
        get => _statusBackground;
        private set => SetProperty(ref _statusBackground, value);
    }

    public SolidColorBrush StatusBorderBrush
    {
        get => _statusBorderBrush;
        private set => SetProperty(ref _statusBorderBrush, value);
    }

    public SolidColorBrush StatusForeground
    {
        get => _statusForeground;
        private set => SetProperty(ref _statusForeground, value);
    }

    public SymbolRegular StatusSymbol
    {
        get => _statusSymbol;
        private set => SetProperty(ref _statusSymbol, value);
    }

    public async Task InitializeAsync()
    {
        await SyncStartupStateAsync();
        await RefreshAdaptersAsync();
    }

    private async Task SyncStartupStateAsync()
    {
        try
        {
            bool enabled = await _startupService.IsAutoStartEnabledAsync();
            _suppressStartupSync = true;
            StartWithWindows = enabled;
        }
        catch {}
        finally
        {
            _suppressStartupSync = false;
        }
    }

    private async Task ToggleStartWithWindowsAsync(bool enable)
    {
        try
        {
            bool ok = await _startupService.SetAutoStartAsync(enable);
            if (!ok)
            {
                _suppressStartupSync = true;
                StartWithWindows = !enable;
                _suppressStartupSync = false;
                SetStatus(StatusTone.Error, "Failed to update Windows startup task.");
                return;
            }

            SetStatus(
                StatusTone.Success,
                enable
                    ? "Start with Windows enabled (starts minimized in tray)."
                    : "Start with Windows disabled.");
        }
        catch (Exception ex)
        {
            _suppressStartupSync = true;
            StartWithWindows = !enable;
            _suppressStartupSync = false;
            SetStatus(StatusTone.Error, $"Startup task error: {ex.Message}");
        }
    }

    private async Task RefreshAdaptersAsync()
    {
        IsBusy = true;
        SetStatus(StatusTone.Info, "Refreshing network adapters...");

        try
        {
            int? previousIndex = SelectedAdapter?.InterfaceIndex;
            IReadOnlyList<NetworkAdapterInfo> found = await _dnsService.GetAllActiveAdaptersAsync();

            Adapters.Clear();
            foreach (NetworkAdapterInfo adapter in found)
            {
                Adapters.Add(adapter);
            }
            OnPropertyChanged(nameof(HasAdapters));
            OnPropertyChanged(nameof(HasMultipleAdapters));

            NetworkAdapterInfo? nextSelection = previousIndex is not null
                ? found.FirstOrDefault(a => a.InterfaceIndex == previousIndex.Value) ?? found.FirstOrDefault()
                : found.FirstOrDefault();

            SelectedAdapter = nextSelection;

            if (nextSelection is null)
            {
                SetStatus(StatusTone.Warning, "No active network adapter found.");
            }
            else if (nextSelection.IsVpnActive)
            {
                SetStatus(StatusTone.Warning, "Active VPN detected; physical adapter DNS may be overridden.");
            }
            else
            {
                SetStatus(StatusTone.Info, $"Ready on {nextSelection.Name}.");
            }
        }
        catch (Exception ex)
        {
            SetStatus(StatusTone.Error, $"Adapter detection failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task BenchmarkAllAsync()
    {
        IsBenchmarking = true;
        SetStatus(StatusTone.Info, "Benchmarking all DNS servers (UDP port 53)...");

        string? customTarget = ValidationService.IsValidIpv4(CustomPrimaryIpv4)
            ? ValidationService.NormalizeIp(CustomPrimaryIpv4)
            : null;
        string? dhcpTarget = SelectedAdapter?.DhcpDefaultIpv4Dns;

        foreach (DnsPresetItemViewModel item in Presets)
        {
            if (item.Kind == DnsPresetKind.Preset ||
                (item.Kind == DnsPresetKind.Custom && customTarget is not null) ||
                (item.Kind == DnsPresetKind.AutomaticDhcp && !string.IsNullOrWhiteSpace(dhcpTarget)))
            {
                item.SetLatencyPending();
            }
            else
            {
                item.SetLatencyNotAvailable();
            }
        }

        try
        {
            Progress<DnsSpeedTestResult> progress = new(res =>
            {
                DnsPresetItemViewModel? row = Presets.FirstOrDefault(p => p.Id == res.Id);
                row?.ApplySpeedResult(res);
            });

            IReadOnlyList<DnsSpeedTestResult> results = await _speedTestService.BenchmarkAllAsync(
                DnsPresets.Presets,
                progress,
                dhcpTarget,
                customTarget);

            foreach (DnsSpeedTestResult res in results)
            {
                DnsPresetItemViewModel? row = Presets.FirstOrDefault(p => p.Id == res.Id);
                row?.ApplySpeedResult(res);
            }

            DnsSpeedTestResult? fastest = results
                .Where(r => r.IsReachable)
                .OrderBy(r => r.LatencyMs)
                .FirstOrDefault();

            if (fastest is not null)
            {
                SetStatus(StatusTone.Success, $"Benchmark complete. Fastest: {fastest.Name} ({fastest.LatencyMs} ms).");
            }
            else
            {
                SetStatus(StatusTone.Warning, "Benchmark finished, but no DNS servers responded within 500 ms.");
            }
        }
        catch (Exception ex)
        {
            SetStatus(StatusTone.Error, $"Benchmark failed: {ex.Message}");
        }
        finally
        {
            IsBenchmarking = false;
        }
    }

    public async Task ApplyPresetFromTrayAsync(DnsPreset preset)
    {
        if (IsBusy)
        {
            return;
        }

        if (SelectedAdapter is null)
        {
            await RefreshAdaptersAsync();
        }

        DnsPresetItemViewModel? item = Presets.FirstOrDefault(p => p.Id == preset.Id);
        if (item is not null)
        {
            SelectedPreset = item;
            await ApplySelectedAsync();
        }
    }

    private async Task CheckLeakAsync()
    {
        if (SelectedAdapter is null)
        {
            return;
        }

        IsCheckingLeak = true;
        SetStatus(StatusTone.Info, "Checking DNS leak and DoH encryption status...");

        try
        {
            DnsVerificationReport report = await _verificationService.VerifyAsync(SelectedAdapter);
            LeakStatusText = report.Summary;
            HasLeakStatus = true;

            if (report.IsReachable && report.IsDnsResolved)
            {
                LeakStatusBackground = report.IsDoHActive ? SuccessBg : InfoBg;
                LeakStatusBorderBrush = report.IsDoHActive ? SuccessBorder : InfoBorder;
                LeakStatusForeground = report.IsDoHActive ? SuccessFg : InfoFg;
                SetStatus(report.IsDoHActive ? StatusTone.Success : StatusTone.Info, report.Summary);
            }
            else
            {
                LeakStatusBackground = WarnBg;
                LeakStatusBorderBrush = WarnBorder;
                LeakStatusForeground = WarnFg;
                SetStatus(StatusTone.Warning, report.Summary);
            }
        }
        catch (Exception ex)
        {
            LeakStatusText = $"Verification error: {ex.Message}";
            LeakStatusBackground = ErrorBg;
            LeakStatusBorderBrush = ErrorBorder;
            LeakStatusForeground = ErrorFg;
            HasLeakStatus = true;
            SetStatus(StatusTone.Error, LeakStatusText);
        }
        finally
        {
            IsCheckingLeak = false;
        }
    }

    private async Task ApplySelectedAsync()
    {
        if (IsBusy || SelectedAdapter is null || SelectedPreset is null)
        {
            return;
        }

        IsBusy = true;
        SetStatus(StatusTone.Info, $"Applying {SelectedPreset.Name} and verifying resolution...");

        try
        {
            DnsApplyResult result = SelectedPreset.Kind == DnsPresetKind.Custom
                ? await _dnsService.ApplyDnsAsync(
                    SelectedAdapter,
                    CustomPrimaryIpv4,
                    CustomSecondaryIpv4,
                    CustomPrimaryIpv6,
                    CustomSecondaryIpv6,
                    EnableDoH)
                : await _dnsService.ApplyPresetAsync(SelectedAdapter, SelectedPreset.Preset, EnableDoH);

            if (result.UpdatedAdapter is not null)
            {
                ReplaceSelectedAdapter(result.UpdatedAdapter);
                RequestScrollToTop?.Invoke(this, EventArgs.Empty);
            }

            if (result.Success)
            {
                HasLeakStatus = false;
                SetStatus(StatusTone.Success, result.Message);
            }
            else if (result.RolledBack)
            {
                SetStatus(StatusTone.Warning, result.Message);
            }
            else
            {
                SetStatus(StatusTone.Error, result.Message);
            }
        }
        catch (Exception ex)
        {
            SetStatus(StatusTone.Error, $"Unexpected error applying DNS: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ResetToDhcpAsync()
    {
        if (IsBusy || SelectedAdapter is null)
        {
            return;
        }

        IsBusy = true;
        SetStatus(StatusTone.Info, $"Resetting {SelectedAdapter.Name} to Automatic (DHCP)...");

        try
        {
            DnsApplyResult result = await _dnsService.ResetToDhcpAsync(SelectedAdapter);
            if (result.UpdatedAdapter is not null)
            {
                ReplaceSelectedAdapter(result.UpdatedAdapter);
                RequestScrollToTop?.Invoke(this, EventArgs.Empty);
            }

            if (result.Success)
            {
                HasLeakStatus = false;
            }
            SetStatus(result.Success ? StatusTone.Success : StatusTone.Error, result.Message);
        }
        catch (Exception ex)
        {
            SetStatus(StatusTone.Error, $"Reset failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ReplaceSelectedAdapter(NetworkAdapterInfo updated)
    {
        int idx = -1;
        for (int i = 0; i < Adapters.Count; i++)
        {
            if (Adapters[i].InterfaceIndex == updated.InterfaceIndex)
            {
                idx = i;
                break;
            }
        }

        if (idx >= 0)
        {
            Adapters[idx] = updated;
        }
        SelectedAdapter = updated;
    }

    private void OnAdapterChanged()
    {
        OnPropertyChanged(nameof(AdapterName));
        OnPropertyChanged(nameof(AdapterDescription));
        OnPropertyChanged(nameof(IsVpnActive));
        OnPropertyChanged(nameof(VpnWarning));
        OnPropertyChanged(nameof(IsAdapterIpv6Enabled));
        OnPropertyChanged(nameof(ActiveDnsDisplay));
        OnPropertyChanged(nameof(ActiveIpv6Display));
        OnPropertyChanged(nameof(ActiveModeId));
        OnPropertyChanged(nameof(CanApply));
        CheckLeakCommand.RaiseCanExecuteChanged();
        ResetDhcpCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();

        string? matchedId = SelectedAdapter switch
        {
            null => null,
            { MatchedPreset: not null } => SelectedAdapter.MatchedPreset.Id,
            { IsStaticIpv4: true } => DnsPresets.CustomOption.Id,
            _ => DnsPresets.AutomaticDhcpOption.Id
        };

        foreach (DnsPresetItemViewModel item in Presets)
        {
            item.IsActiveOnAdapter = item.Id == matchedId;
            if (item.Kind == DnsPresetKind.AutomaticDhcp)
            {
                item.UpdateDhcpSubtitle(SelectedAdapter?.DhcpDefaultIpv4Dns);
            }
        }

        ReorderPresetsWithActiveFirst(matchedId);

        if (SelectedPreset is null)
        {
            SelectedPreset = Presets.FirstOrDefault(p => p.IsActiveOnAdapter) ?? Presets.FirstOrDefault();
        }
    }

    private void ReorderPresetsWithActiveFirst(string? matchedId)
    {
        List<DnsPresetItemViewModel> desiredOrder = _defaultPresetOrder
            .OrderByDescending(item => item.Id == matchedId)
            .ToList();

        for (int targetIdx = 0; targetIdx < desiredOrder.Count; targetIdx++)
        {
            DnsPresetItemViewModel targetItem = desiredOrder[targetIdx];
            int currentIdx = Presets.IndexOf(targetItem);
            if (currentIdx != targetIdx && currentIdx >= 0)
            {
                Presets.Move(currentIdx, targetIdx);
            }
        }
    }

    private void ValidateCustomInputs()
    {
        if (!IsCustomSelected)
        {
            _isCustomInputValid = false;
            OnPropertyChanged(nameof(CanApply));
            ApplyCommand.RaiseCanExecuteChanged();
            return;
        }

        if (string.IsNullOrWhiteSpace(CustomPrimaryIpv4))
        {
            SetCustomValidation(false, "Primary IPv4 DNS is required.", WarnFg);
            return;
        }

        if (!ValidationService.IsValidIpv4(CustomPrimaryIpv4))
        {
            SetCustomValidation(false, "Primary IPv4 is invalid (loopback, multicast, or malformed).", ErrorFg);
            return;
        }

        if (!string.IsNullOrWhiteSpace(CustomSecondaryIpv4) &&
            !ValidationService.IsValidIpv4(CustomSecondaryIpv4))
        {
            SetCustomValidation(false, "Secondary IPv4 is invalid (loopback, multicast, or malformed).", ErrorFg);
            return;
        }

        if (!string.IsNullOrWhiteSpace(CustomPrimaryIpv6) &&
            !ValidationService.IsValidIpv6(CustomPrimaryIpv6))
        {
            SetCustomValidation(false, "Primary IPv6 is invalid (loopback, link-local, multicast, or malformed).", ErrorFg);
            return;
        }

        if (!string.IsNullOrWhiteSpace(CustomSecondaryIpv6))
        {
            if (string.IsNullOrWhiteSpace(CustomPrimaryIpv6))
            {
                SetCustomValidation(false, "Enter Primary IPv6 before specifying Secondary IPv6.", ErrorFg);
                return;
            }
            if (!ValidationService.IsValidIpv6(CustomSecondaryIpv6))
            {
                SetCustomValidation(false, "Secondary IPv6 is invalid (loopback, link-local, multicast, or malformed).", ErrorFg);
                return;
            }
        }

        string note = !IsAdapterIpv6Enabled && !string.IsNullOrWhiteSpace(CustomPrimaryIpv6)
            ? "IPv4 valid (IPv6 disabled on adapter and will be skipped)."
            : "DNS addresses are valid and ready to apply.";
        SetCustomValidation(true, note, SuccessFg);
    }

    private void SetCustomValidation(bool isValid, string message, SolidColorBrush foreground)
    {
        _isCustomInputValid = isValid;
        CustomValidationMessage = message;
        CustomValidationForeground = foreground;
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(StatusTone tone, string message)
    {
        StatusMessage = message;
        (StatusBackground, StatusBorderBrush, StatusForeground, StatusSymbol) = tone switch
        {
            StatusTone.Success => (SuccessBg, SuccessBorder, SuccessFg, SymbolRegular.CheckmarkCircle16),
            StatusTone.Warning => (WarnBg, WarnBorder, WarnFg, SymbolRegular.Warning16),
            StatusTone.Error => (ErrorBg, ErrorBorder, ErrorFg, SymbolRegular.ErrorCircle16),
            _ => (InfoBg, InfoBorder, InfoFg, SymbolRegular.GlobeShield20)
        };
    }

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        SolidColorBrush brush = new(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
