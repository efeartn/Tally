using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Tally.App.Converters;
using Tally.App.Platform.Windows;
using Tally.App.Themes;
using Tally.App.ViewModels;
using Tally.App.Views;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Services;
using Tally.Core.Settings;
using Tally.Core.Updates;

namespace Tally.App;

public partial class App : Application
{
    private WindowsWorkerSupervisor? _workerSupervisor;
    private IdlerCoordinator? _idlerCoordinator;
    private LocalArtworkCacheService? _artworkCache;
    private GitHubUpdateService? _updateService;
    private WindowsTrayService? _trayService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private DispatcherTimer? _environmentTimer;
    private DispatcherTimer? _idlerTimer;
    private int _envTickCount;
    private bool _isIdlerTickRunning;
    private bool _cleanedUp;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppDomain.CurrentDomain.UnhandledException += (_, _) => EmergencyCleanupWorkers();
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var steamLocator = new WindowsSteamLocator();
        var libraryScanner = new SteamLibraryScanner();
        var processGuard = new WindowsGameProcessGuard();
        var metadataResolver = new WindowsSteamMetadataResolver();
        var metadataCache = new LocalMetadataCache();
        var settingsStore = new AppSettingsStore();
        var updateApplier = new WindowsUpdateApplier();
        var fileDialogService = new WindowsFileDialogService();

        _artworkCache = new LocalArtworkCacheService();
        _updateService = new GitHubUpdateService();
        _workerSupervisor = new WindowsWorkerSupervisor();
        _idlerCoordinator = new IdlerCoordinator(_workerSupervisor);
        _trayService = new WindowsTrayService();

        _mainViewModel = new MainViewModel(
            steamLocator,
            libraryScanner,
            _workerSupervisor,
            _idlerCoordinator,
            processGuard,
            _artworkCache,
            metadataResolver,
            metadataCache,
            settingsStore,
            _updateService,
            updateApplier,
            SystemTimeProvider.Instance,
            action =>
            {
                if (Dispatcher.CheckAccess())
                {
                    action();
                }
                else
                {
                    Dispatcher.BeginInvoke(action);
                }
            },
            fileDialogService,
            preset => ThemeAccentManager.ApplyAccent(preset),
            lowRam => BitmapImageCache.ApplyLowRamMode(lowRam),
            () =>
            {
                BitmapImageCache.Headers.Clear();
                BitmapImageCache.Icons.Clear();
            });

        _mainViewModel.TrayStatusChanged += (_, status) =>
            _trayService.UpdateStatus(status.IdlingCount, status.IsSteamConnected);
        _mainViewModel.PropertyChanged += OnMainViewModelPropertyChanged;
        _mainViewModel.ExitForUpdateRequested += (_, _) => Dispatcher.BeginInvoke(ExitApplication);

        _mainWindow = new MainWindow(_mainViewModel);

        _mainViewModel.MinimizeToTrayRequested += (_, _) => MinimizeToTray(showNotification: true);
        _trayService.OpenRequested += (_, _) => RestoreMainWindow();
        _trayService.StopAllRequested += async (_, _) =>
        {
            try
            {
                if (_idlerCoordinator is not null)
                {
                    await _idlerCoordinator.StopAllAsync();
                }
            }
            catch
            {
                // Keep tray thread safe against supervisor shutdown exceptions.
            }
        };
        _trayService.ExitRequested += (_, _) => ExitApplication();

        _mainViewModel.Initialize();
        _mainWindow.Show();

        // Background off-UI-thread environment polling: Steam status every 5s, process guard every 10s.
        _environmentTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(5),
        };
        _environmentTimer.Tick += (_, _) =>
        {
            bool scanProcesses = (++_envTickCount % 2) == 0;
            _ = _mainViewModel?.PollEnvironmentAsync(includeProcessScan: scanProcesses);
        };
        _environmentTimer.Start();

        // 1s idler timer ONLY ticks while at least one game is actively idling (0% idle CPU overhead).
        _idlerTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _idlerTimer.Tick += async (_, _) =>
        {
            if (_isIdlerTickRunning || _mainViewModel is null)
            {
                return;
            }
            _isIdlerTickRunning = true;
            try
            {
                await _mainViewModel.TickIdlerTimersAsync();
            }
            catch
            {
                // Ignore transient tick errors during shutdown.
            }
            finally
            {
                _isIdlerTickRunning = false;
            }
        };

        // Check GitHub Releases automatically in the background shortly after startup.
        _ = CheckUpdatesAfterStartupAsync();
    }

    private async Task CheckUpdatesAfterStartupAsync()
    {
        try
        {
            await Task.Delay(1200).ConfigureAwait(false);
            if (!_cleanedUp && _mainViewModel is not null)
            {
                await _mainViewModel.CheckForUpdatesOnStartupAsync().ConfigureAwait(false);
            }
        }
        catch
        {
            // Never interrupt startup on offline update check.
        }
    }

    private void OnMainViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ActiveIdlerCount) && _mainViewModel is not null && _idlerTimer is not null)
        {
            if (_mainViewModel.ActiveIdlerCount > 0 && !_idlerTimer.IsEnabled)
            {
                _idlerTimer.Start();
            }
            else if (_mainViewModel.ActiveIdlerCount == 0 && _idlerTimer.IsEnabled)
            {
                _idlerTimer.Stop();
            }
        }
    }

    public void MinimizeToTray(bool showNotification)
    {
        if (_mainWindow is null)
        {
            return;
        }

        _mainWindow.Hide();
        if (showNotification && _mainViewModel is not null)
        {
            string msg = _mainViewModel.ActiveIdlerCount > 0
                ? $"Idling {_mainViewModel.ActiveIdlerCount} game(s) in the background."
                : "Tally is minimized to the system tray.";
            _trayService?.ShowBalloon("Tally", msg);
        }
    }

    public void RestoreMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }
        _mainWindow.Activate();
    }

    public void ExitApplication()
    {
        _mainWindow?.AllowRealClose();
        CleanupResources();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupResources();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        EmergencyCleanupWorkers();
        MessageBox.Show(
            $"Tally encountered an unexpected error and closed all worker sessions safely.\n\n{e.Exception.Message}",
            "Tally Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
        ExitApplication();
    }

    private void CleanupResources()
    {
        if (_cleanedUp)
        {
            return;
        }
        _cleanedUp = true;

        _environmentTimer?.Stop();
        _idlerTimer?.Stop();
        if (_mainViewModel is not null)
        {
            _mainViewModel.PropertyChanged -= OnMainViewModelPropertyChanged;
            _mainViewModel.Dispose();
        }
        _trayService?.Dispose();

        try
        {
            _idlerCoordinator?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch
        {
            // Job Object disposal below guarantees worker termination.
        }

        try
        {
            _workerSupervisor?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch
        {
            // Ignore shutdown timeout.
        }

        _updateService?.Dispose();
        _artworkCache?.Dispose();
    }

    private void EmergencyCleanupWorkers()
    {
        try
        {
            _workerSupervisor?.EmergencyTerminateAll();
        }
        catch
        {
            // Best-effort emergency cleanup.
        }
    }
}
