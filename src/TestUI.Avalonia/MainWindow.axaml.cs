using System.Reflection;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using TestUI.Hosting;
using TestUI.Presentation;
using TestUI.Presentation.Tree;

namespace TestUI.Desktop;

/// <summary>The main window.</summary>
internal sealed partial class MainWindow : Window, IUserInterface
{
    private const double CompactWidth = 900;

    private bool _isDisposed;

    public MainWindow()
    {
        InitializeComponent();
        TestList.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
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

    public async Task OpenUriAsync(Uri uri)
    {
        await Launcher.LaunchUriAsync(uri);
    }

    public async Task ShowAboutAsync()
    {
        var version = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var about = new Window
        {
            Title = Strings.ActionAbout,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(32),
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = "TestUI", FontSize = 22, FontWeight = FontWeight.SemiBold },
                    new SelectableTextBlock { Text = version },
                },
            },
        };
        await about.ShowDialog(this);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        // On macOS, the shortcuts of the system menu bar do this.
        if (ViewModel is { } viewModel && !OperatingSystem.IsMacOS())
        {
            KeyBindings.Clear();

            foreach (var action in new[] { viewModel.Open, viewModel.Build, viewModel.Refresh, viewModel.RunAll, viewModel.RunSelected, viewModel.Repeat, viewModel.Stop, viewModel.ToggleLog })
            {
                KeyBindings.Add(new KeyBinding { Gesture = Converters.ParseGesture(action.Shortcut)!, Command = action.Command });
            }
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        if (ViewModel is { } viewModel)
        {
            viewModel.ShowLabels = e.NewSize.Width >= CompactWidth;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key is Key.F && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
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
        Hide();
        _ = CloseAsync(Host);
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

    private void OnArrowPressed(object? sender, PointerPressedEventArgs e)
    {
        Toggle(sender);
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        Toggle(sender);
    }

    private void Toggle(object? sender)
    {
        if (sender is Control { DataContext: TestNode node })
        {
            ViewModel?.SetExpanded(node, !node.IsExpanded);
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { SelectedNode: { } node } viewModel || e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        e.Handled = true;

        if (e.Key is Key.Right)
        {
            viewModel.SetExpanded(node, true);
        }
        else if (node.IsExpanded)
        {
            viewModel.SetExpanded(node, false);
        }
        else if (node.Parent is { } parent)
        {
            viewModel.SelectedNode = parent;
            TestList.ScrollIntoView(parent);
        }
    }
}
