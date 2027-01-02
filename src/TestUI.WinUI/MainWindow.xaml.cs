using System.Diagnostics;
using System.Runtime.InteropServices;

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;

using TestUI.Hosting;
using TestUI.Presentation;

using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.System;

namespace TestUI.WinUI;

/// <summary>The main window.</summary>
internal sealed partial class MainWindow : Window, IUserInterface
{
    private const double StackedWidth = 640;
    private const int MinWidth = 420;
    private const int MinHeight = 360;

    private static readonly WindowSize _defaultSize = new(1180, 760, IsMaximized: false);

    private readonly AppHost _host;
    private bool _isClosing;
    private double _labeledWidth;

    public MainWindow(LaunchRequest request)
    {
        _host = AppHost.Start(this, request, BringToFront);
        ViewModel = _host.ViewModel;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico"));
        ApplyTheme(ViewModel.Settings.Theme);
        RestoreSize();
        AddOptions(ViewModel.Groupings, GroupMenu.Items, GroupFlyout.Items);
        AddOptions(ViewModel.Sortings, SortMenu.Items, SortFlyout.Items);
        AddOptions(ViewModel.Configurations, ConfigurationMenu.Items);
        AddOptions(ViewModel.BuildPolicies, BeforeRunMenu.Items);
        UpdateFrameworkMenu();
        ViewModel.Frameworks.CollectionChanged += (_, _) => UpdateFrameworkMenu();
        UpdateRecentMenu();
        ViewModel.Settings.RecentFiles.CollectionChanged += (_, _) => UpdateRecentMenu();
        AddShortcuts();
        Root.PreviewKeyDown += OnSessionKeyDown;
        AppWindow.Closing += OnClosing;
    }

    public MainViewModel ViewModel { get; }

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

    public async Task<string?> PickSessionFileAsync(string name)
    {
        var picker = new FileSavePicker(AppWindow.Id) { SuggestedFileName = name };
        picker.FileTypeChoices.Add(Strings.SessionFileType, [MainViewModel.SessionFileExtension]);

        return (await picker.PickSaveFileAsync())?.Path;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirm)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.RequestedTheme,
            Title = title,
            Content = message,
            PrimaryButtonText = confirm,
            CloseButtonText = Strings.ActionCancel,
            DefaultButton = ContentDialogButton.Close,
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public async Task OpenUriAsync(Uri uri)
    {
        await Launcher.LaunchUriAsync(uri);
    }

    public Task OpenFileAsync(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

        return Task.CompletedTask;
    }

    public Task CopyAsync(string text)
    {
        var data = new DataPackage();
        data.SetText(text);

        try
        {
            Clipboard.SetContent(data);
            // Keeps the text when TestUI closes.
            Clipboard.Flush();
        }
        catch (COMException)
        {
            // Another application is using the clipboard. The user can try again.
        }

        return Task.CompletedTask;
    }

    public void ApplyTheme(AppTheme theme)
    {
        (Root.RequestedTheme, AppWindow.TitleBar.PreferredTheme) = theme switch
        {
            AppTheme.Light => (ElementTheme.Light, TitleBarTheme.Light),
            AppTheme.Dark => (ElementTheme.Dark, TitleBarTheme.Dark),
            _ => (ElementTheme.Default, TitleBarTheme.UseDefaultAppMode),
        };
    }

    private static void AddOptions(IReadOnlyList<MenuOption> options, params IList<MenuFlyoutItemBase>[] menus)
    {
        foreach (var menu in menus)
        {
            // Items of the same group exclude each other, even in different menus.
            var group = Guid.NewGuid().ToString();

            foreach (var option in options)
            {
                var item = new RadioMenuFlyoutItem { Text = option.Label, Command = option.Select, GroupName = group, IsChecked = option.IsSelected };
                option.PropertyChanged += (_, _) => item.IsChecked = option.IsSelected;
                menu.Add(item);
            }
        }
    }

    private void UpdateFrameworkMenu()
    {
        FrameworkMenu.Items.Clear();
        AddOptions(ViewModel.Frameworks, FrameworkMenu.Items);
    }

    private void UpdateRecentMenu()
    {
        RecentMenu.Items.Clear();
        RecentMenu.IsEnabled = ViewModel.Settings.RecentFiles.Count > 0;

        foreach (var file in ViewModel.Settings.RecentFiles)
        {
            RecentMenu.Items.Add(new MenuFlyoutItem { Text = file.Path, Command = file.Open });
        }

        RecentMenu.Items.Add(new MenuFlyoutSeparator());
        RecentMenu.Items.Add(new ActionMenuItem { Action = ViewModel.ClearRecentFiles });
    }

    private double GetScale()
    {
        return GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
    }

    private void RestoreSize()
    {
        var size = ViewModel.Settings.WindowSize ?? _defaultSize;
        var scale = GetScale();
        AppWindow.Resize(new SizeInt32((int)(size.Width * scale), (int)(size.Height * scale)));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(MinWidth * scale);
            presenter.PreferredMinimumHeight = (int)(MinHeight * scale);

            if (size.IsMaximized)
            {
                presenter.Maximize();
            }
        }
    }

    private void SaveSize()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        var scale = GetScale();

        // Only a restored window has a size of its own.
        ViewModel.Settings.SaveWindowSize(presenter.State is OverlappedPresenterState.Restored
            ? new WindowSize(AppWindow.Size.Width / scale, AppWindow.Size.Height / scale, IsMaximized: false)
            : (ViewModel.Settings.WindowSize ?? _defaultSize) with { IsMaximized = presenter.State is OverlappedPresenterState.Maximized });
    }

    private void AddShortcuts()
    {
        foreach (var action in ViewModel.Actions.Where(action => action.Shortcut.Length > 0 && action != ViewModel.NextSession && action != ViewModel.PreviousSession))
        {
            AddShortcut(action.Shortcut, () =>
            {
                if (action.Command.CanExecute(null))
                {
                    action.Command.Execute(null);
                }
            });
        }

        AddShortcut("Ctrl+F", Tests.FocusSearch);
        AddShortcut("Escape", () => ViewModel.IsSettingsOpen = false);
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
                case ",":
                    // Neither has VK_OEM_COMMA.
                    accelerator.Key = (VirtualKey)188;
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

    private void OnSessionKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Tab &&
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
        {
            var reverse = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            var command = reverse ? ViewModel.PreviousSession.Command : ViewModel.NextSession.Command;
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }

            e.Handled = true;
        }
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
        SaveSize();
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

    private void OnBackRequested(TitleBar sender, object args)
    {
        ViewModel.IsSettingsOpen = false;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Stack(e.NewSize.Width < StackedWidth);
    }

    private void OnToolbarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ReferenceEquals(sender, Toolbar) && ViewModel.ShowLabels)
        {
            _labeledWidth = e.NewSize.Width;
        }

        ViewModel.ShowLabels = _labeledWidth <= ToolbarSpace.ActualWidth;
    }

    /// <summary>Puts the details below the tree when the window is narrow.</summary>
    private void Stack(bool isStacked)
    {
        Splitter.Visibility = isStacked ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(Tests, isStacked ? 3 : 1);
        Grid.SetColumnSpan(Details, isStacked ? 3 : 1);
        Grid.SetColumn(Details, isStacked ? 0 : 2);
        Grid.SetRow(Details, isStacked ? 1 : 0);
        Panes.RowSpacing = isStacked ? 8 : 0;
        Panes.RowDefinitions[1].Height = isStacked ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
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

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
}
