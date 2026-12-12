using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Tally.App.Converters;
using Tally.App.Platform;
using Tally.App.Themes;
using Tally.App.ViewModels;
using Tally.App.Views;
using Tally.Core.Library;
using Tally.Core.Services;
using Tally.Core.Settings;
using Tally.Core.Updates;

namespace Tally.App;

public sealed partial class App : Application
{
    private ProcessWorkerSupervisor? _workerSupervisor;
    private IdlerCoordinator? _idlerCoordinator;
    private DesktopTrayService? _trayService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private DispatcherTimer? _environmentTimer;
    private DispatcherTimer? _idlerTimer;
    private GitHubUpdateService? _updateService;
    private LocalArtworkCacheService? _artworkCache;
    private int _envTickCount;
    private bool _isIdlerTickRunning;
    private bool _cleanedUp;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            AppDomain.CurrentDomain.UnhandledException += (_, _) => EmergencyCleanupWorkers();
            desktop.Exit += (_, _) => CleanupResources();

            InitializeDesktopSession(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void InitializeDesktopSession(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var steamLocator = PlatformServiceFactory.CreateSteamLocator();
        var libraryScanner = new SteamLibraryScanner();
        var processGuard = PlatformServiceFactory.CreateGameProcessGuard();
        var metadataResolver = PlatformServiceFactory.CreateMetadataResolver(steamLocator);
        var metadataCache = new LocalMetadataCache();
        var settingsStore = new AppSettingsStore();
        var updateApplier = PlatformServiceFactory.CreateUpdateApplier();
        var fileDialogService = PlatformServiceFactory.CreateFileDialogService(() => _mainWindow);

        _artworkCache = new LocalArtworkCacheService();
        _updateService = new GitHubUpdateService();
        _workerSupervisor = PlatformServiceFactory.CreateWorkerSupervisor(steamLocator);
        _idlerCoordinator = new IdlerCoordinator(_workerSupervisor);
        _trayService = PlatformServiceFactory.CreateTrayService();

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
            timeProvider: null,
            dispatchToUi: action =>
            {
                if (Dispatcher.UIThread.CheckAccess())
                {
                    action();
                }
                else
                {
                    Dispatcher.UIThread.Post(action);
                }
            },
            fileDialogService: fileDialogService,
            applyAccentCallback: preset => ThemeAccentManager.ApplyAccent(preset, Resources),
            applyLowRamCallback: ApplyLowRamModeToApp,
            clearImageMemoryCacheCallback: () =>
            {
                BitmapImageCache.Headers.Clear();
                BitmapImageCache.Icons.Clear();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);
            });

        _mainViewModel.TrayStatusChanged += (_, status) =>
            _trayService.UpdateStatus(status.IdlingCount, status.IsSteamConnected);
        _mainViewModel.PropertyChanged += OnMainViewModelPropertyChanged;
        _mainViewModel.ExitForUpdateRequested += (_, _) => Dispatcher.UIThread.Post(ExitApplication);

        _mainWindow = new MainWindow(_mainViewModel);
        _mainWindow.ApplyLowRamMode(_mainViewModel.LowRamMode);
        desktop.MainWindow = _mainWindow;

        _mainViewModel.MinimizeToTrayRequested += (_, _) => MinimizeToTray(showNotification: true);
        _trayService.OpenRequested += (_, _) => Dispatcher.UIThread.Post(RestoreMainWindow);
        _trayService.StopAllRequested += (_, _) => Dispatcher.UIThread.Post(async () =>
        {
            if (_mainViewModel is null || !_mainViewModel.StopAllIdlingCommand.CanExecute(null))
            {
                return;
            }

            try
            {
                await _mainViewModel.StopAllIdlingCommand.ExecuteAsync(null);
            }
            catch
            {
                // Avoid crashing the process on async void tray dispatch failures.
            }
        });
        _trayService.ExitRequested += (_, _) => Dispatcher.UIThread.Post(ExitApplication);

        _mainViewModel.Initialize();

        _environmentTimer = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) =>
        {
            _envTickCount++;
            bool scanProcesses = _envTickCount % 2 == 0;
            _ = _mainViewModel?.PollEnvironmentAsync(includeProcessScan: scanProcesses);
        });
        _environmentTimer.Start();

        // 1s idler timer ONLY ticks while at least one game is actively idling (0% idle CPU overhead).
        _idlerTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, async (_, _) =>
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
            finally
            {
                _isIdlerTickRunning = false;
            }
        });

        _mainWindow.Show();
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1.8)).ConfigureAwait(false);
            if (!_cleanedUp && _mainViewModel is not null)
            {
                await _mainViewModel.CheckForUpdatesOnStartupAsync().ConfigureAwait(false);
            }
        });
    }

    private void ApplyLowRamModeToApp(bool lowRamMode)
    {
        BitmapImageCache.ApplyLowRamMode(lowRamMode);
        if (Dispatcher.UIThread.CheckAccess())
        {
            _mainWindow?.ApplyLowRamMode(lowRamMode);
        }
        else
        {
            Dispatcher.UIThread.Post(() => _mainWindow?.ApplyLowRamMode(lowRamMode));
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

        if (_trayService is not { IsAvailable: true })
        {
            _mainWindow.WindowState = WindowState.Minimized;
            return;
        }

        _mainWindow.Hide();
        if (showNotification && _mainViewModel is not null)
        {
            string msg = _mainViewModel.ActiveIdlerCount > 0
                ? $"Idling {_mainViewModel.ActiveIdlerCount} {(_mainViewModel.ActiveIdlerCount == 1 ? "game" : "games")} in the background."
                : "Running in the background. Right-click the tray icon to open or exit.";
            _trayService.ShowBalloon("Tally", msg);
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
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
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
        _updateService?.Dispose();
        _artworkCache?.Dispose();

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
