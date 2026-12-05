using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Manages the Windows system-tray icon via Avalonia's native TrayIcon without WinForms dependencies.
/// </summary>
public sealed class WindowsTrayService : IDisposable
{
    private readonly TrayIcon _trayIcon;
    private readonly NativeMenuItem _statusItem;
    private readonly NativeMenuItem _stopAllItem;
    private bool _disposed;

    public WindowsTrayService()
    {
        _statusItem = new NativeMenuItem("Tally — Ready") { IsEnabled = false };

        var openItem = new NativeMenuItem("Open Tally");
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        _stopAllItem = new NativeMenuItem("Stop All Idlers") { IsEnabled = false };
        _stopAllItem.Click += (_, _) => StopAllRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = new NativeMenuItem("Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var menu = new NativeMenu();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(openItem);
        menu.Items.Add(_stopAllItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = LoadTrayIcon(),
            ToolTipText = "Tally — Steam Achievement Manager & Idler",
            Menu = menu,
            IsVisible = true,
        };
        _trayIcon.Clicked += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        if (Application.Current is { } app)
        {
            TrayIcon.SetIcons(app, [_trayIcon]);
        }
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

        string status = idlingCount > 0
            ? $"Tally — Idling {idlingCount} {(idlingCount == 1 ? "game" : "games")}"
            : isSteamOnline
                ? "Tally — Steam connected"
                : "Tally — Waiting for Steam";

        _statusItem.Header = status;
        _trayIcon.ToolTipText = status;
        _stopAllItem.IsEnabled = idlingCount > 0;
    }

    public void ShowBalloon(string title, string message)
    {
        if (_disposed)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(message))
        {
            _trayIcon.ToolTipText = string.IsNullOrWhiteSpace(message) ? title : $"{title} — {message}";
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _trayIcon.IsVisible = false;
        if (Application.Current is { } app)
        {
            TrayIcon.SetIcons(app, []);
        }

        _trayIcon.Dispose();
    }

    private static WindowIcon? LoadTrayIcon()
    {
        try
        {
            using Stream stream = AssetLoader.Open(new Uri("avares://Tally/Assets/tally.ico"));
            return new WindowIcon(stream);
        }
        catch
        {
            return null;
        }
    }
}
