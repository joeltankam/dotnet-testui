using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

using TestUI.Hosting;
using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>The main window.</summary>
internal sealed partial class MainWindow : Window, IUserInterface
{
    private const double StackedWidth = 640;

    private bool _isDisposed;
    private double _labeledWidth;
    private double _compactWidth;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(KeyDownEvent, OnSessionKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Released when the window closes.</summary>
    public AppHost? Host { get; set; }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    public void BringToFront()
    {
        if (WindowState is WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public async Task InvokeAsync(Action action)
    {
        await Dispatcher.UIThread.InvokeAsync(action);
    }

    public async Task<IReadOnlyList<string>> PickFilesAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.FilePickerTitle,
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(Strings.FilePickerType) { Patterns = [.. MainViewModel.SupportedExtensions.Select(extension => $"*{extension}")] }],
        });

        return GetPaths(files);
    }

    public async Task<string?> PickSessionFileAsync(string name)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            DefaultExtension = MainViewModel.SessionFileExtension,
            FileTypeChoices = [new FilePickerFileType(Strings.SessionFileType) { Patterns = [$"*{MainViewModel.SessionFileExtension}"] }],
        });

        return file?.TryGetLocalPath();
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirm)
    {
        var cancel = new Button { Content = Strings.ActionCancel, IsCancel = true };
        var accept = new Button { Content = confirm };
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 20,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, accept },
                    },
                },
            },
        };
        cancel.Click += (_, _) => dialog.Close(false);
        accept.Click += (_, _) => dialog.Close(true);
        dialog.Opened += (_, _) => cancel.Focus();

        return await dialog.ShowDialog<bool>(this);
    }

    public async Task OpenUriAsync(Uri uri)
    {
        await Launcher.LaunchUriAsync(uri);
    }

    public async Task OpenFileAsync(string path)
    {
        await Launcher.LaunchFileInfoAsync(new FileInfo(path));
    }

    public async Task CopyAsync(string text)
    {
        if (Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    public void ApplyTheme(AppTheme theme)
    {
        RequestedThemeVariant = theme switch
        {
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (ViewModel is not { } viewModel)
        {
            return;
        }

        viewModel.Log.CollectionChanged += (_, _) => FollowLog();
        NativeMenu.SetMenu(this, MainMenu.Create(viewModel));
        ApplyTheme(viewModel.Settings.Theme);

        if (viewModel.Settings.WindowSize is { } size)
        {
            (Width, Height) = (size.Width, size.Height);
            WindowState = size.IsMaximized ? WindowState.Maximized : WindowState.Normal;
        }

        // On macOS, the shortcuts of the system menu bar do this.
        if (!OperatingSystem.IsMacOS())
        {
            foreach (var action in viewModel.Actions.Where(action => action.Shortcut.Length > 0 && action != viewModel.NextSession && action != viewModel.PreviousSession))
            {
                KeyBindings.Add(new KeyBinding { Gesture = Converters.ParseGesture(action.Shortcut)!, Command = action.Command });
            }
        }
    }
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        Stack(e.NewSize.Width < StackedWidth);
    }

    private void OnHeaderSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (ViewModel is not { } viewModel || !Header.IsVisible)
        {
            return;
        }

        var available = Header.Bounds.Width;
        // Measure only the layout that has actually been applied, before switching modes.
        if (sender == Toolbar && OverflowActions.IsVisible)
        {
            if (viewModel.ShowLabels)
            {
                _labeledWidth = e.NewSize.Width;
            }
            else
            {
                _compactWidth = e.NewSize.Width;
            }
        }

        viewModel.ShowLabels = _labeledWidth <= available;
        OverflowActions.IsVisible = _compactWidth <= available;
        MoreActions.IsVisible = !OverflowActions.IsVisible;
    }

    /// <summary>Puts the details below the tree when the window is narrow.</summary>
    private void Stack(bool isStacked)
    {
        Splitter.IsVisible = !isStacked;
        Grid.SetColumnSpan(Tests, isStacked ? 3 : 1);
        Grid.SetColumnSpan(Details, isStacked ? 3 : 1);
        Grid.SetColumn(Details, isStacked ? 0 : 2);
        Grid.SetRow(Details, isStacked ? 1 : 0);
        Panes.RowSpacing = isStacked ? 8 : 0;
        Panes.RowDefinitions[1].Height = isStacked ? GridLength.Star : new GridLength(0);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key is Key.F && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
        {
            Tests.FocusSearch();
            e.Handled = true;
        }

        else if (e.Key is Key.Escape && ViewModel is { IsSettingsOpen: true } viewModel)
        {
            viewModel.IsSettingsOpen = false;
            e.Handled = true;
        }
    }

    private void OnSessionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Tab && e.KeyModifiers is KeyModifiers.Control or (KeyModifiers.Control | KeyModifiers.Shift) && ViewModel is { } viewModel)
        {
            var command = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? viewModel.PreviousSession.Command : viewModel.NextSession.Command;
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }

            e.Handled = true;
        }
    }

    /// <summary>Hides the window at once, then closes it when the test processes have ended.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (_isDisposed || Host is null)
        {
            return;
        }

        e.Cancel = true;
        _isDisposed = true;
        SaveSize();
        Hide();
        _ = CloseAsync(Host);
    }

    /// <summary>Shows the latest entry, unless the user scrolled up to read an older one.</summary>
    private void FollowLog()
    {
        const double Tolerance = 20;

        if (LogScroll.Offset.Y + LogScroll.Viewport.Height >= LogScroll.Extent.Height - Tolerance)
        {
            Dispatcher.UIThread.Post(LogScroll.ScrollToEnd, DispatcherPriority.Background);
        }
    }

    private void SaveSize()
    {
        if (ViewModel is { } viewModel)
        {
            // Only a normal window has a size of its own.
            var size = WindowState is WindowState.Normal || viewModel.Settings.WindowSize is null ? new WindowSize(Width, Height, IsMaximized: false) : viewModel.Settings.WindowSize;
            viewModel.Settings.SaveWindowSize(size with { IsMaximized = WindowState is WindowState.Maximized });
        }
    }

    private async Task CloseAsync(AppHost host)
    {
        try
        {
            await host.DisposeAsync();
        }
        finally
        {
            // The window is hidden: without this, the process would stay alive unnoticed.
            Close();
        }
    }

    private static List<string> GetPaths(IEnumerable<IStorageItem>? items)
    {
        return [.. (items ?? []).Select(item => item.TryGetLocalPath()).OfType<string>()];
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var paths = GetPaths(e.DataTransfer.TryGetFiles());

        if (ViewModel is { } viewModel && paths.Count > 0)
        {
            _ = viewModel.OpenFilesAsync(paths);
        }
    }
}
