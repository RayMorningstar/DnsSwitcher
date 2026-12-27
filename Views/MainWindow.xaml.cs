using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DnsSwitcher.Services;
using DnsSwitcher.ViewModels;
using Wpf.Ui.Controls;

namespace DnsSwitcher.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly TrayService _trayService;
    private bool _isExplicitExit;

    public MainWindow() : this(startMinimized: false)
    {
    }

    public MainWindow(bool startMinimized)
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _trayService = new TrayService(
            onOpenWindow: RestoreFromTray,
            onSelectPreset: preset => _viewModel.ApplyPresetFromTrayAsync(preset),
            onResetDhcp: () => _viewModel.ResetToDhcpAsync(),
            onExit: ExitApplication);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.RequestScrollToTop += OnRequestScrollToTop;

        if (startMinimized)
        {
            WindowState = WindowState.Minimized;
            ShowInTaskbar = false;
            _ = InitializeAsyncCore();
        }
        else
        {
            Loaded += OnWindowLoaded;
        }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && _viewModel.MinimizeToTray)
        {
            Hide();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isExplicitExit && _viewModel.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.RequestScrollToTop -= OnRequestScrollToTop;
        _trayService.Dispose();
        base.OnClosed(e);
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnWindowLoaded;
        await InitializeAsyncCore();
    }

    private async Task InitializeAsyncCore()
    {
        await _viewModel.InitializeAsync();
        SyncTrayStatus();
        RefreshWindowHeight();
        ScrollPresetListToTop();
    }

    private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try
            {
                DragMove();
            }
            catch {}
        }
    }

    private void OnMinimizeClicked(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnCloseClicked(object sender, RoutedEventArgs e) =>
        Close();

    private void OnCustomDnsPanelVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        RefreshWindowHeight();

    private void RefreshWindowHeight()
    {
        Dispatcher.BeginInvoke(() =>
        {
            SizeToContent = SizeToContent.Manual;
            SizeToContent = SizeToContent.Height;
        }, DispatcherPriority.Loaded);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ActiveDnsDisplay) or
            nameof(MainViewModel.ActiveModeId) or
            nameof(MainViewModel.SelectedAdapter))
        {
            SyncTrayStatus();
        }
    }

    private void OnRequestScrollToTop(object? sender, EventArgs e) =>
        ScrollPresetListToTop();

    private void ScrollPresetListToTop()
    {
        Dispatcher.BeginInvoke(() =>
        {
            ScrollViewer? sv = FindVisualChild<ScrollViewer>(PresetListBox);
            if (sv is not null)
            {
                sv.ScrollToTop();
            }
            else if (PresetListBox.Items.Count > 0)
            {
                PresetListBox.ScrollIntoView(PresetListBox.Items[0]);
            }
        }, DispatcherPriority.Loaded);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed)
            {
                return typed;
            }

            T? nested = FindVisualChild<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }
        return null;
    }

    private void SyncTrayStatus() =>
        _trayService.UpdateStatus(_viewModel.ActiveDnsDisplay, _viewModel.ActiveModeId);

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        _trayService.Dispose();
        Application.Current.Shutdown();
    }
}
