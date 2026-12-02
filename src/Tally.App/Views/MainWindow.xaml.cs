using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Tally.App.Platform.Windows;
using Tally.App.ViewModels;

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

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose && _viewModel.ActiveIdlerCount > 0)
        {
            e.Cancel = true;
            if (Application.Current is App tallyApp)
            {
                tallyApp.MinimizeToTray(showNotification: true);
            }
            return;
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

    private void OnGameTileMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GameItemViewModel game })
        {
            _viewModel.OpenGameForManagementCommand.Execute(game.AppId);
        }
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
