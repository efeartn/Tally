using System.IO;
using System.Reflection;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Manages the Windows notification area (System Tray) icon and quick actions for idling.
/// </summary>
public sealed class WindowsTrayService : IDisposable
{
    private const string EmbeddedIconName = "Tally.App.Assets.tally.ico";

    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ToolStripMenuItem _stopAllMenuItem;
    private readonly Drawing.Icon? _icon;
    private bool _disposed;

    public WindowsTrayService()
    {
        _icon = LoadEmbeddedIcon();

        var menu = new WinForms.ContextMenuStrip();
        var openItem = new WinForms.ToolStripMenuItem("Open Tally");
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        _stopAllMenuItem = new WinForms.ToolStripMenuItem("Stop All Idling")
        {
            Enabled = false,
        };
        _stopAllMenuItem.Click += (_, _) => StopAllRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = new WinForms.ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        menu.Items.Add(openItem);
        menu.Items.Add(_stopAllMenuItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _icon ?? Drawing.SystemIcons.Application,
            Text = "Tally — Ready",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? OpenRequested;
    public event EventHandler? StopAllRequested;
    public event EventHandler? ExitRequested;

    public void UpdateStatus(int idlingCount, bool isSteamOnline)
    {
        if (_disposed)
        {
            return;
        }

        _stopAllMenuItem.Enabled = idlingCount > 0;
        string status = idlingCount > 0
            ? $"Tally — Idling {idlingCount} {(idlingCount == 1 ? "game" : "games")}"
            : isSteamOnline
                ? "Tally — Connected to Steam"
                : "Tally — Steam offline";

        // WinForms NotifyIcon.Text enforces a strict 63-character maximum.
        _notifyIcon.Text = status.Length <= 63 ? status : status[..63];
    }

    public void ShowBalloon(string title, string message)
    {
        if (_disposed)
        {
            return;
        }
        _notifyIcon.ShowBalloonTip(2500, title, message, WinForms.ToolTipIcon.Info);
    }

    private static Drawing.Icon? LoadEmbeddedIcon()
    {
        try
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedIconName);
            return stream is not null ? new Drawing.Icon(stream) : null;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon?.Dispose();
    }
}
