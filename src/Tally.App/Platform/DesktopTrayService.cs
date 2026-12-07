using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Tally.App.Platform;

/// <summary>
/// Manages the cross-platform system-tray / menu-bar icon via Avalonia's native TrayIcon,
/// degrading gracefully on minimal Linux desktop environments without tray support.
/// </summary>
public sealed class DesktopTrayService : IDisposable
{
    private readonly TrayIcon? _trayIcon;
    private readonly NativeMenuItem? _statusItem;
    private readonly NativeMenuItem? _stopAllItem;
    private bool _disposed;

    public DesktopTrayService()
    {
        try
        {
            _statusItem = new NativeMenuItem("Tally — Ready") { IsEnabled = false };

            var openItem = new NativeMenuItem("Open Tally");
            openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

            _stopAllItem = new NativeMenuItem("Stop All Idlers") { IsEnabled = false };
            _stopAllItem.Click += (_, _) => StopAllRequested?.Invoke(this, EventArgs.Empty);

            string exitText = OperatingSystem.IsMacOS() ? "Quit Tally" : "Exit";
            var exitItem = new NativeMenuItem(exitText);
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

            IsAvailable = true;
        }
        catch
        {
            IsAvailable = false;
            try
            {
                _trayIcon?.Dispose();
            }
            catch
            {
                // Ignore cleanup failure on tray-less desktop environments.
            }
            _trayIcon = null;
        }
    }

    public bool IsAvailable { get; }

    public event EventHandler? OpenRequested;
    public event EventHandler? StopAllRequested;
    public event EventHandler? ExitRequested;

    public void UpdateStatus(int idlingCount, bool isSteamOnline)
    {
        if (_disposed || !IsAvailable || _trayIcon is null || _statusItem is null || _stopAllItem is null)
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
        if (_disposed || !IsAvailable || _trayIcon is null)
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
        if (_trayIcon is not null)
        {
            try
            {
                _trayIcon.IsVisible = false;
                if (Application.Current is { } app)
                {
                    TrayIcon.SetIcons(app, []);
                }
                _trayIcon.Dispose();
            }
            catch
            {
                // Ignore tray shutdown exceptions.
            }
        }
    }

    private static WindowIcon? LoadTrayIcon()
    {
        try
        {
            string uri = OperatingSystem.IsWindows()
                ? "avares://Tally/Assets/tally.ico"
                : "avares://Tally/Assets/tally-64.png";
            using Stream stream = AssetLoader.Open(new Uri(uri));
            return new WindowIcon(stream);
        }
        catch
        {
            return null;
        }
    }
}
