using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Tally.App.Platform.Windows;
using Tally.App.ViewModels;
using Tally.Core.Settings;

namespace Tally.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _allowRealClose;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
        InitializeComponent();

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        SizeChanged += OnWindowSizeChanged;
    }

    public void AllowRealClose() => _allowRealClose = true;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        EnableImmersiveDarkTitlebar();
        _viewModel.UpdateViewportWidth(ActualWidth);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (!_viewModel.IsQuickSwitcherOpen &&
                !_viewModel.IsUpdateModalOpen &&
                !_viewModel.IsResetConfirmationOpen &&
                !_viewModel.IsDripModalOpen &&
                !_viewModel.IsSettingsDrawerOpen)
            {
                TextBox? target = _viewModel.ActiveSection switch
                {
                    AppSection.Library => LibrarySearchBox,
                    AppSection.Idler => IdlerPickerSearchBox,
                    AppSection.Achievements when _viewModel.ManagerSubTab == ManagerSubTabKind.Stats => StatsSearchBox,
                    AppSection.Achievements => AchievementSearchBox,
                    _ => null,
                };

                if (target is not null && target.IsVisible)
                {
                    target.Focus();
                    target.SelectAll();
                    e.Handled = true;
                    return;
                }
            }
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose)
        {
            bool minimizeToTray = _viewModel.CloseBehavior switch
            {
                CloseBehaviorKind.AlwaysMinimizeToTray => true,
                CloseBehaviorKind.SmartTrayWhenIdling => _viewModel.ActiveIdlerCount > 0,
                _ => false,
            };

            if (minimizeToTray)
            {
                e.Cancel = true;
                if (Application.Current is App tallyApp)
                {
                    tallyApp.MinimizeToTray(showNotification: true);
                }
                return;
            }
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        SizeChanged -= OnWindowSizeChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);

        if (Application.Current is App tallyApp)
        {
            tallyApp.ExitApplication();
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewModel.UpdateViewportWidth(e.NewSize.Width);
    }

    private void EnableImmersiveDarkTitlebar()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        int useDark = 1;
        if (NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
        {
            _ = NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE_LEGACY, ref useDark, sizeof(int));
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsQuickSwitcherOpen) && _viewModel.IsQuickSwitcherOpen)
        {
            Dispatcher.BeginInvoke(() =>
            {
                QuickSwitcherSearchBox.Focus();
                QuickSwitcherSearchBox.SelectAll();
            });
        }
    }

    private void OnOverlayBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            _viewModel.CloseQuickSwitcherCommand.Execute(null);
        }
    }

    private void OnUpdateBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender) && !_viewModel.IsDownloadingUpdate)
        {
            _viewModel.CloseUpdateModalCommand.Execute(null);
        }
    }

    private void OnResetBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            _viewModel.CancelResetStatsCommand.Execute(null);
        }
    }

    private void OnDripBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            _viewModel.CloseDripModalCommand.Execute(null);
        }
    }

    private void OnSettingsBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender))
        {
            _viewModel.CloseSettingsDrawerCommand.Execute(null);
        }
    }

    private void OnGameTileMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GameItemViewModel game } &&
            !(e.OriginalSource is DependencyObject dep && FindAncestor<System.Windows.Controls.Button>(dep) is not null))
        {
            _viewModel.OpenGameForManagementCommand.Execute(game.AppId);
        }
    }

    private void OnAchievementRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 &&
            sender is FrameworkElement { DataContext: AchievementItemViewModel ach } &&
            e.OriginalSource is DependencyObject dep &&
            FindAncestor<CheckBox>(dep) is null)
        {
            _viewModel.ToggleAchievementItemCommand.Execute(ach);
            e.Handled = true;
        }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void OnQuickSwitcherKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            if (_viewModel.QuickSwitcherResults.Count > 0)
            {
                _viewModel.SelectedQuickSwitcherIndex =
                    (_viewModel.SelectedQuickSwitcherIndex + 1) % _viewModel.QuickSwitcherResults.Count;
                QuickSwitcherListBox.ScrollIntoView(QuickSwitcherListBox.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (_viewModel.QuickSwitcherResults.Count > 0)
            {
                int prev = _viewModel.SelectedQuickSwitcherIndex - 1;
                _viewModel.SelectedQuickSwitcherIndex = prev < 0 ? _viewModel.QuickSwitcherResults.Count - 1 : prev;
                QuickSwitcherListBox.ScrollIntoView(QuickSwitcherListBox.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            if (shift)
            {
                _viewModel.IdleQuickSwitcherItemCommand.Execute(null);
            }
            else
            {
                _viewModel.ExecuteQuickSwitcherItemCommand.Execute(null);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _viewModel.CloseQuickSwitcherCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnQuickSwitcherDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (QuickSwitcherListBox.SelectedItem is QuickSwitcherItem item)
        {
            _viewModel.ExecuteQuickSwitcherItemCommand.Execute(item);
        }
        else
        {
            QuickSwitcherSearchBox.Focus();
        }
    }
}
