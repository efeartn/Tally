using System.Windows;
using System.Windows.Threading;
using Tally.App.Platform.Windows;
using Tally.App.ViewModels;
using Tally.App.Views;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Services;

namespace Tally.App;

public partial class App : Application
{
    private WindowsWorkerSupervisor? _workerSupervisor;
    private IdlerCoordinator? _idlerCoordinator;
    private LocalArtworkCacheService? _artworkCache;
    private WindowsTrayService? _trayService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private DispatcherTimer? _environmentTimer;
    private DispatcherTimer? _idlerTimer;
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
        _artworkCache = new LocalArtworkCacheService();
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
            });

        _mainViewModel.TrayStatusChanged += (_, status) =>
            _trayService.UpdateStatus(status.IdlingCount, status.IsSteamConnected);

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

        _environmentTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(3),
        };
        _environmentTimer.Tick += (_, _) => _mainViewModel?.PollEnvironment();
        _environmentTimer.Start();

        _idlerTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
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
        _idlerTimer.Start();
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
        _mainViewModel?.Dispose();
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
