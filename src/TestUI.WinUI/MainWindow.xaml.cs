using System.Reflection;

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;

using TestUI.Hosting;
using TestUI.Presentation;
using TestUI.Presentation.Tree;

using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;

namespace TestUI.WinUI;

/// <summary>The main window.</summary>
internal sealed partial class MainWindow : Window, IUserInterface
{
    private const double CompactWidth = 900;

    private readonly AppHost _host;
    private bool _isClosing;

    public MainWindow(LaunchRequest request)
    {
        _host = AppHost.Start(this, request, BringToFront);
        ViewModel = _host.ViewModel;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        Resize(1100, 720);
        AddShortcuts();
        AppWindow.Closing += OnClosing;
    }

    public MainViewModel ViewModel { get; }

    public static object? ToObject(TestNode? node)
    {
        return node;
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
    }

    public Task InvokeAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isQueued = DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                action();
                done.SetResult();
            }
            catch (Exception exception)
            {
                // The caller decides what a failure means.
                done.SetException(exception);
            }
        });

        // The queue refuses work only when the window is gone.
        return isQueued ? done.Task : Task.CompletedTask;
    }

    public async Task<IReadOnlyList<string>> PickFilesAsync()
    {
        var picker = new FileOpenPicker(AppWindow.Id);

        foreach (var extension in MainViewModel.SupportedExtensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        return [.. (await picker.PickMultipleFilesAsync()).Select(file => file.Path)];
    }

    public async Task OpenUriAsync(Uri uri)
    {
        await Launcher.LaunchUriAsync(uri);
    }

    public async Task ShowAboutAsync()
    {
        var version = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var dialog = new ContentDialog { XamlRoot = Root.XamlRoot, Title = "TestUI", Content = version, CloseButtonText = "OK" };
        await dialog.ShowAsync();
    }

    private void Resize(int width, int height)
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(width * scale), (int)(height * scale)));
    }

    private void AddShortcuts()
    {
        foreach (var action in new[] { ViewModel.Open, ViewModel.Build, ViewModel.Refresh, ViewModel.RunAll, ViewModel.RunSelected, ViewModel.Repeat, ViewModel.Stop, ViewModel.ToggleLog })
        {
            AddShortcut(action.Shortcut, () =>
            {
                if (action.Command.CanExecute(null))
                {
                    action.Command.Execute(null);
                }
            });
        }

        AddShortcut("Ctrl+F", () => SearchBox.Focus(FocusState.Keyboard));
    }

    private void AddShortcut(string shortcut, Action execute)
    {
        var accelerator = new KeyboardAccelerator();

        foreach (var part in shortcut.Split('+'))
        {
            switch (part)
            {
                case "Ctrl":
                    accelerator.Modifiers |= VirtualKeyModifiers.Control;
                    break;
                case "Shift":
                    accelerator.Modifiers |= VirtualKeyModifiers.Shift;
                    break;
                case ".":
                    // VK_OEM_PERIOD has no name in this enumeration.
                    accelerator.Key = (VirtualKey)190;
                    break;
                default:
                    accelerator.Key = Enum.Parse<VirtualKey>(part);
                    break;
            }
        }

        accelerator.Invoked += (_, args) =>
        {
            args.Handled = true;
            execute();
        };
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Root.KeyboardAccelerators.Add(accelerator);
    }

    /// <summary>Hides the window at once, then closes it when the test processes have ended.</summary>
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_isClosing)
        {
            return;
        }

        args.Cancel = true;
        _isClosing = true;
        sender.Hide();
        _ = CloseAsync();
    }

    private async Task CloseAsync()
    {
        try
        {
            await _host.DisposeAsync();
        }
        finally
        {
            // The window is hidden: without this, the process would stay alive unnoticed.
            Close();
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ViewModel.ShowLabels = e.NewSize.Width >= CompactWidth;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems) ? DataPackageOperation.Copy : DataPackageOperation.None;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            _ = OpenDroppedFilesAsync(e.DataView);
        }
    }

    private async Task OpenDroppedFilesAsync(DataPackageView data)
    {
        var items = await data.GetStorageItemsAsync();
        await ViewModel.OpenFilesAsync([.. items.OfType<StorageFile>().Select(file => file.Path)]);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedNode = TestList.SelectedItem as TestNode;
    }

    private void OnArrowTapped(object sender, TappedRoutedEventArgs e)
    {
        Toggle(sender);
    }

    private void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        Toggle(sender);
    }

    private void Toggle(object sender)
    {
        if (TestList.ItemFromContainer(FindRow(sender as DependencyObject)) is TestNode node)
        {
            ViewModel.SetExpanded(node, !node.IsExpanded);
        }
    }

    private static ListViewItem? FindRow(DependencyObject? element)
    {
        while (element is not null and not ListViewItem)
        {
            element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element);
        }

        return element as ListViewItem;
    }

    private void OnTreeKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.SelectedNode is not { } node || e.Key is not (VirtualKey.Left or VirtualKey.Right))
        {
            return;
        }

        e.Handled = true;

        if (e.Key is VirtualKey.Right)
        {
            ViewModel.SetExpanded(node, true);
        }
        else if (node.IsExpanded)
        {
            ViewModel.SetExpanded(node, false);
        }
        else if (node.Parent is { } parent)
        {
            ViewModel.SelectedNode = parent;
            TestList.ScrollIntoView(parent);
        }
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
}
