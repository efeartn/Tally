using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tally.App.ViewModels;
using Tally.Core.Settings;

namespace Tally.App.Views;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel? _viewModel;
    private bool _allowRealClose;

    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Opened += (_, _) => ViewModel?.UpdateViewportWidth(Bounds.Width);
        SizeChanged += OnWindowSizeChanged;
        KeyDown += OnWindowKeyDown;
        Closing += OnWindowClosing;
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        if (viewModel.IsMacOsPlatform)
        {
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome;
            Classes.Set("mac-os", true);
        }
        else
        {
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
            Classes.Set("mac-os", false);
        }

        ApplyLowRamMode(viewModel.LowRamMode);
    }

    public MainViewModel? ViewModel => _viewModel ?? DataContext as MainViewModel;

    public void AllowRealClose() => _allowRealClose = true;

    public void ApplyLowRamAppearance(bool lowRamMode) => ApplyLowRamMode(lowRamMode);

    public void ApplyLowRamMode(bool lowRamMode)
    {
        Classes.Set("low-ram", lowRamMode);
        if (lowRamMode)
        {
            TransparencyLevelHint = [WindowTransparencyLevel.None];
        }
        else if (OperatingSystem.IsWindows())
        {
            TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        }
        else if (OperatingSystem.IsMacOS())
        {
            TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None];
        }
        else
        {
            TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
        {
            bool isMaximized = WindowState == WindowState.Maximized;
            Classes.Set("maximized", isMaximized);
            UpdateMaximizeButtonGlyph(isMaximized);
        }
        else if (change.Property == ActualTransparencyLevelProperty)
        {
            Classes.Set("no-transparency", ActualTransparencyLevel == WindowTransparencyLevel.None);
        }
    }

    private void UpdateMaximizeButtonGlyph(bool isMaximized)
    {
        if (MaximizeGlyph is not null && RestoreGlyph is not null)
        {
            MaximizeGlyph.IsVisible = !isMaximized;
            RestoreGlyph.IsVisible = isMaximized;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.LowRamMode) && ViewModel is { } vm)
        {
            ApplyLowRamMode(vm.LowRamMode);
        }
        else if (e.PropertyName == nameof(MainViewModel.IsQuickSwitcherOpen) && ViewModel is { IsQuickSwitcherOpen: true })
        {
            DispatcherFocusQuickSwitcher();
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowRealClose || Design.IsDesignMode)
        {
            return;
        }

        MainViewModel? vm = ViewModel;
        if (vm is not null)
        {
            bool minimizeToTray = vm.CloseBehavior switch
            {
                CloseBehaviorKind.AlwaysMinimizeToTray => true,
                CloseBehaviorKind.SmartTrayWhenIdling => vm.ActiveIdlerCount > 0,
                _ => false,
            };

            if (minimizeToTray)
            {
                e.Cancel = true;
                if (Application.Current is App tallyApp)
                {
                    tallyApp.MinimizeToTray(showNotification: true);
                }
                else
                {
                    Hide();
                }

                return;
            }
        }

        if (Application.Current is App app)
        {
            e.Cancel = true;
            app.ExitApplication();
        }
    }

    private void OnWindowSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        ViewModel?.UpdateViewportWidth(e.NewSize.Width);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        MainViewModel? vm = ViewModel;
        if (vm is null)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (vm.HasDismissibleOverlayOrMode)
            {
                vm.HandleEscapeCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Source is Visual src && src.FindAncestorOfType<TextBox>(includeSelf: true) is { } tb)
            {
                if (tb == LibrarySearchBox && !string.IsNullOrEmpty(vm.LibrarySearchQuery))
                {
                    vm.ClearLibrarySearchCommand.Execute(null);
                    e.Handled = true;
                }
                else if (tb == AchievementSearchBox && !string.IsNullOrEmpty(vm.AchievementSearchQuery))
                {
                    vm.AchievementSearchQuery = string.Empty;
                    e.Handled = true;
                }
                else if (tb == StatsSearchBox && !string.IsNullOrEmpty(vm.StatsSearchQuery))
                {
                    vm.ClearStatsSearchCommand.Execute(null);
                    e.Handled = true;
                }
                else if (tb == IdlerPickerSearchBox && !string.IsNullOrEmpty(vm.IdlerPickerSearchQuery))
                {
                    vm.ClearIdlerPickerSearchCommand.Execute(null);
                    e.Handled = true;
                }
            }
            return;
        }

        if (vm.HasBlockingModalOpen)
        {
            return;
        }

        if (e.Key == Key.F5)
        {
            if (vm.RefreshSteamAndLibraryCommand.CanExecute(null)) vm.RefreshSteamAndLibraryCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (!HasPrimaryModifier(e.KeyModifiers, vm.IsMacOsPlatform))
        {
            return;
        }

        if (e.Key is Key.D1 or Key.D2 or Key.D3 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3 &&
            (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Alt)) == 0)
        {
            vm.IsSettingsDrawerOpen = false;
            vm.IsQuickSwitcherOpen = false;
            vm.ActiveSection = e.Key switch
            {
                Key.D1 or Key.NumPad1 => AppSection.Library,
                Key.D2 or Key.NumPad2 => AppSection.Achievements,
                _ => AppSection.Idler,
            };
            e.Handled = true;
            return;
        }

        if (e.Key == Key.K)
        {
            vm.OpenQuickSwitcherCommand.Execute(null);
            DispatcherFocusQuickSwitcher();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F)
        {
            FocusActiveSearchBox(vm);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.R)
        {
            if (vm.RefreshSteamAndLibraryCommand.CanExecute(null)) vm.RefreshSteamAndLibraryCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.S &&
            vm.ActiveSection == AppSection.Achievements &&
            vm.CommitChangesCommand.CanExecute(null))
        {
            vm.CommitChangesCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.A &&
            vm.ActiveSection == AppSection.Achievements &&
            vm.ManagerSubTab == ManagerSubTabKind.Achievements &&
            vm.IsAchievementSelectMode &&
            !IsInsideTextBox(e.Source as Visual))
        {
            vm.SelectAllVisibleAchievementsCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static bool IsInsideTextBox(Visual? visual) =>
        visual?.FindAncestorOfType<TextBox>(includeSelf: true) is not null;

    private static bool HasPrimaryModifier(KeyModifiers modifiers, bool isMacOs) =>
        isMacOs
            ? modifiers.HasFlag(KeyModifiers.Meta) || modifiers.HasFlag(KeyModifiers.Control)
            : modifiers.HasFlag(KeyModifiers.Control);

    private void FocusActiveSearchBox(MainViewModel vm)
    {
        TextBox? target = vm.ActiveSection switch
        {
            AppSection.Library => LibrarySearchBox,
            AppSection.Idler => IdlerPickerSearchBox,
            AppSection.Achievements => vm.ManagerSubTab == ManagerSubTabKind.Stats
                ? StatsSearchBox
                : AchievementSearchBox,
            _ => null,
        };

        target?.Focus();
        target?.SelectAll();
    }

    private void DispatcherFocusQuickSwitcher()
    {
        Dispatcher.UIThread.Post(() =>
        {
            QuickSwitcherInput?.Focus();
            QuickSwitcherInput?.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.Source is Visual visual && IsInteractiveElement(visual))
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            ToggleWindowMaximize();
            return;
        }

        BeginMoveDrag(e);
    }

    private void OnMinimizeWindowClick(object? sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void OnMaximizeWindowClick(object? sender, RoutedEventArgs e)
        => ToggleWindowMaximize();

    private void OnCloseWindowClick(object? sender, RoutedEventArgs e)
        => Close();

    private void ToggleWindowMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnOpenQuickSwitcherClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.OpenQuickSwitcherCommand.Execute(null);
        DispatcherFocusQuickSwitcher();
    }

    private void OnQuickSwitcherInputKeyDown(object? sender, KeyEventArgs e)
    {
        MainViewModel? vm = ViewModel;
        if (vm is null)
        {
            return;
        }

        if (e.Key == Key.Down && vm.QuickSwitcherResults.Count > 0)
        {
            vm.SelectedQuickSwitcherIndex = Math.Min(vm.QuickSwitcherResults.Count - 1, vm.SelectedQuickSwitcherIndex + 1);
            QuickSwitcherList?.ScrollIntoView(vm.QuickSwitcherResults[vm.SelectedQuickSwitcherIndex]);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Up && vm.QuickSwitcherResults.Count > 0)
        {
            vm.SelectedQuickSwitcherIndex = Math.Max(0, vm.SelectedQuickSwitcherIndex - 1);
            QuickSwitcherList?.ScrollIntoView(vm.QuickSwitcherResults[vm.SelectedQuickSwitcherIndex]);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (HasPrimaryModifier(e.KeyModifiers, vm.IsMacOsPlatform))
            {
                vm.IdleQuickSwitcherItemCommand.Execute(null);
            }
            else
            {
                vm.ExecuteQuickSwitcherItemCommand.Execute(null);
            }

            e.Handled = true;
        }
    }

    private void OnQuickSwitcherListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual visual && IsInteractiveElement(visual))
        {
            return;
        }

        if (e.Source is Visual src &&
            src.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: QuickSwitcherItem item })
        {
            ViewModel?.ExecuteQuickSwitcherItemCommand.Execute(item);
            e.Handled = true;
        }
    }

    private void OnInputSubmitKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        MainViewModel? vm = ViewModel;
        if (vm is null)
        {
            return;
        }

        if (sender == EmptyManagerAppIdBox)
        {
            vm.LoadManualAppIdCommand.Execute(null);
            e.Handled = true;
        }
        else if (sender == IdlerCustomAutoStopBox)
        {
            vm.ApplyCustomAutoStopCommand.Execute(null);
            e.Handled = true;
        }
        else if (sender == IdlerManualAppIdBox)
        {
            vm.StartIdleByManualAppIdCommand.Execute(null);
            e.Handled = true;
        }
        else if (sender == IdlerNewPresetBox)
        {
            vm.SaveIdlerPresetCommand.Execute(null);
            e.Handled = true;
        }
        else if ((sender == DripMinDelayBox || sender == DripMaxDelayBox) &&
                 vm.StartDripUnlockCommand.CanExecute(null))
        {
            vm.StartDripUnlockCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnGameCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual visual && IsInteractiveElement(visual))
        {
            return;
        }

        if (sender is not Control { DataContext: GameItemViewModel game })
        {
            return;
        }

        PointerPointProperties props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed)
        {
            ViewModel?.ToggleIdleGameCommand.Execute(game.AppId);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed)
        {
            ViewModel?.OpenGameForManagementCommand.Execute(game.AppId);
            e.Handled = true;
        }
    }

    private void OnGameContextManageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.OpenGameForManagementCommand.Execute(game.AppId);
        }
    }

    private void OnGameContextIdleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.ToggleIdleGameCommand.Execute(game.AppId);
        }
    }

    private void OnGameContextStoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.OpenSteamStorePageCommand.Execute(game.AppId);
        }
    }

    private void OnGameContextCopyAppIdClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.CopyAppIdCommand.Execute(game.AppId);
        }
    }

    private void OnGameContextOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.OpenGameInstallFolderCommand.Execute(game.AppId);
        }
    }

    private void OnAchievementContextCopyTitleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: AchievementItemViewModel ach })
        {
            ViewModel?.CopyAchievementTextCommand.Execute(ach.DisplayTitle);
        }
    }

    private void OnAchievementContextCopyIdClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: AchievementItemViewModel ach })
        {
            ViewModel?.CopyAchievementTextCommand.Execute(ach.Id);
        }
    }

    private void OnAchievementContextRevertClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: AchievementItemViewModel ach })
        {
            ViewModel?.RevertAchievementCommand.Execute(ach);
        }
    }

    private void OnGameContextFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.ToggleFavoriteGameCommand.Execute(game.AppId);
        }
    }

    private void OnGameContextHideClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.ToggleHideGameCommand.Execute(game.AppId);
        }
    }

    private void OnAchievementRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.Source is Visual visual && IsInteractiveElement(visual))
        {
            return;
        }

        if (sender is Control { DataContext: AchievementItemViewModel ach })
        {
            ViewModel?.ToggleAchievementItemCommand.Execute(ach);
            e.Handled = true;
        }
    }

    private void OnIdlerPickerRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.Source is Visual visual && IsInteractiveElement(visual))
        {
            return;
        }

        if (sender is Control { DataContext: GameItemViewModel game })
        {
            ViewModel?.TogglePickerGameSelectionCommand.Execute(game);
            e.Handled = true;
        }
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!Equals(e.Source, sender))
        {
            return;
        }

        MainViewModel? vm = ViewModel;
        if (vm is null)
        {
            return;
        }

        if (sender == QuickSwitcherOverlay)
        {
            vm.CloseQuickSwitcherCommand.Execute(null);
        }
        else if (sender == SettingsDrawerOverlay)
        {
            vm.CloseSettingsDrawerCommand.Execute(null);
        }
        else if (sender == DripModalOverlay)
        {
            vm.CloseDripModalCommand.Execute(null);
        }
        else if (sender == ResetModalOverlay)
        {
            vm.CancelResetStatsCommand.Execute(null);
        }
        else if (sender == UpdateModalOverlay && vm.CloseUpdateModalCommand.CanExecute(null))
        {
            vm.CloseUpdateModalCommand.Execute(null);
        }
    }

    private static bool IsInteractiveElement(Visual visual)
    {
        return visual.FindAncestorOfType<Button>(includeSelf: true) is not null
            || visual.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null
            || visual.FindAncestorOfType<CheckBox>(includeSelf: true) is not null
            || visual.FindAncestorOfType<RadioButton>(includeSelf: true) is not null
            || visual.FindAncestorOfType<TextBox>(includeSelf: true) is not null
            || visual.FindAncestorOfType<ComboBox>(includeSelf: true) is not null
            || visual.FindAncestorOfType<ToggleSwitch>(includeSelf: true) is not null;
    }
}
