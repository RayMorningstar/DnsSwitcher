using System.IO;
using System.Windows;
using DnsSwitcher.Models;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DnsSwitcher.Services;

public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _statusItem;
    private readonly Forms.ToolStripMenuItem _resetItem;
    private readonly Dictionary<string, Forms.ToolStripMenuItem> _presetItems = [];
    private readonly Drawing.Icon _trayIcon;
    private bool _disposed;

    public TrayService(
        Action onOpenWindow,
        Func<DnsPreset, Task> onSelectPreset,
        Func<Task> onResetDhcp,
        Action onExit)
    {
        _trayIcon = LoadAppIcon();
        _menu = new Forms.ContextMenuStrip
        {
            Renderer = new DarkTrayRenderer(),
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Font = new Drawing.Font("Segoe UI", 9.5f)
        };

        _statusItem = new Forms.ToolStripMenuItem("Active: Checking...")
        {
            Enabled = false,
            ForeColor = Drawing.Color.FromArgb(148, 163, 184)
        };
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new Forms.ToolStripSeparator());

        foreach (DnsPreset preset in DnsPresets.Presets)
        {
            Forms.ToolStripMenuItem item = new(preset.Name)
            {
                ForeColor = Drawing.Color.FromArgb(248, 250, 252),
                Tag = preset
            };
            item.Click += async (_, _) => await onSelectPreset(preset);
            _presetItems[preset.Id] = item;
            _menu.Items.Add(item);
        }

        _menu.Items.Add(new Forms.ToolStripSeparator());

        _resetItem = new Forms.ToolStripMenuItem("Reset to DHCP")
        {
            ForeColor = Drawing.Color.FromArgb(34, 211, 238)
        };
        _resetItem.Click += async (_, _) => await onResetDhcp();
        _menu.Items.Add(_resetItem);

        _menu.Items.Add(new Forms.ToolStripSeparator());

        Forms.ToolStripMenuItem openItem = new("Open DNS Switcher")
        {
            ForeColor = Drawing.Color.FromArgb(248, 250, 252),
            Font = new Drawing.Font("Segoe UI", 9.5f, Drawing.FontStyle.Bold)
        };
        openItem.Click += (_, _) => onOpenWindow();
        _menu.Items.Add(openItem);

        Forms.ToolStripMenuItem exitItem = new("Exit")
        {
            ForeColor = Drawing.Color.FromArgb(252, 165, 165)
        };
        exitItem.Click += (_, _) => onExit();
        _menu.Items.Add(exitItem);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "DNS Switcher",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => onOpenWindow();
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                onOpenWindow();
            }
        };
    }

    public void UpdateStatus(string activeDnsSummary, string? activeModeId)
    {
        if (_disposed)
        {
            return;
        }

        string statusText = $"Active: {activeDnsSummary}";
        _statusItem.Text = statusText.Length > 58 ? $"{statusText[..55]}..." : statusText;

        string tooltip = $"DNS Switcher - {activeDnsSummary}";
        _notifyIcon.Text = tooltip.Length > 60 ? $"{tooltip[..57]}..." : tooltip;

        foreach ((string id, Forms.ToolStripMenuItem item) in _presetItems)
        {
            item.Checked = string.Equals(id, activeModeId, StringComparison.Ordinal);
        }

        _resetItem.Checked = string.Equals(activeModeId, DnsPresets.AutomaticDhcpOption.Id, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _trayIcon.Dispose();
    }

    private static Drawing.Icon LoadAppIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (resource?.Stream is not null)
            {
                using Stream stream = resource.Stream;
                return new Drawing.Icon(stream);
            }
        }
        catch {}

        try
        {
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            {
                Drawing.Icon? extracted = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch {}

        return (Drawing.Icon)Drawing.SystemIcons.Shield.Clone();
    }

    private sealed class DarkTrayRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkTrayRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled
                ? Drawing.Color.FromArgb(148, 163, 184)
                : e.Item.ForeColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            using Drawing.SolidBrush bg = new(Drawing.Color.FromArgb(19, 43, 30));
            using Drawing.Pen pen = new(Drawing.Color.FromArgb(74, 222, 128), 1.6f);
            Drawing.Rectangle rect = new(e.ImageRectangle.X + 2, e.ImageRectangle.Y + 2, e.ImageRectangle.Width - 4, e.ImageRectangle.Height - 4);
            e.Graphics.FillRectangle(bg, rect);
            e.Graphics.DrawLines(pen,
            [
                new Drawing.Point(rect.Left + 3, rect.Top + rect.Height / 2),
                new Drawing.Point(rect.Left + rect.Width / 2 - 1, rect.Bottom - 4),
                new Drawing.Point(rect.Right - 3, rect.Top + 3)
            ]);
        }
    }

    private sealed class DarkColorTable : Forms.ProfessionalColorTable
    {
        private static readonly Drawing.Color Bg = Drawing.Color.FromArgb(26, 29, 36);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(37, 46, 66);
        private static readonly Drawing.Color Border = Drawing.Color.FromArgb(43, 48, 60);
        private static readonly Drawing.Color Accent = Drawing.Color.FromArgb(59, 130, 246);

        public override Drawing.Color MenuBorder => Border;
        public override Drawing.Color MenuItemBorder => Accent;
        public override Drawing.Color MenuItemSelected => Hover;
        public override Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override Drawing.Color ToolStripDropDownBackground => Bg;
        public override Drawing.Color ImageMarginGradientBegin => Bg;
        public override Drawing.Color ImageMarginGradientMiddle => Bg;
        public override Drawing.Color ImageMarginGradientEnd => Bg;
        public override Drawing.Color SeparatorDark => Border;
        public override Drawing.Color SeparatorLight => Border;
    }
}
