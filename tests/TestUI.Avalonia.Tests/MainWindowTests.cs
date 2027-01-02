using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using TestUI.Contracts;
using TestUI.Desktop.Tests;
using TestUI.Presentation;

[assembly: AvaloniaTestApplication(typeof(TestApplication))]

namespace TestUI.Desktop.Tests;

internal static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>().UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}

/// <summary>Checks the window and saves screenshots to artifacts/screenshots.</summary>
[TestFixture(TestOf = typeof(MainWindow))]
internal sealed class MainWindowTests
{
    private MainWindow _window = null!;
    private MainViewModel _viewModel = null!;

    [SetUp]
    public void ShowWindow()
    {
        _window = new MainWindow();
        _viewModel = new MainViewModel(new SampleEngine(), _window, new SampleSettings(), new SampleEditors(), TimeProvider.System);
        _window.DataContext = _viewModel;
        _window.Show();
    }

    [TearDown]
    public async Task CloseWindowAsync()
    {
        _window.Close();
        await _viewModel.DisposeAsync();
    }

    [AvaloniaTest]
    public void Window_ShouldInviteToOpen_WhenItIsEmpty()
    {
        Assert.That(_viewModel.IsEmpty, Is.True);
        Assert.That(Find<SessionTabsView>(null).IsEffectivelyVisible, Is.False);
        Assert.That(Find<StackPanel>("Toolbar").IsEffectivelyVisible, Is.False);
        SaveScreenshot("avalonia-empty");
    }

    [AvaloniaTest]
    public async Task Tree_ShouldShowLiveResults([Values("Light", "Dark")] string theme)
    {
        _window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        await ShowRunAsync();

        var rows = _window.GetVisualDescendants().OfType<ListBoxItem>().Count(row => row.IsVisible);
        Assert.That(rows, Is.GreaterThan(10));
        Assert.That(Find<SelectableTextBlock>("DetailsMessage").Text, Does.StartWith("The receipt is wrong."));
        SaveScreenshot($"avalonia-{theme.ToLowerInvariant()}");
    }

    [AvaloniaTest]
    public async Task Toolbar_ShouldKeepActionsOnTheLeftAndHideLabels_WhenTheWindowNarrows()
    {
        await ShowRunAsync();
        AssertToolbarLayout(showLabels: true);

        _window.Width = 480;
        await WaitUntilAsync(() => _window.ClientSize.Width == 480);
        Dispatcher.UIThread.RunJobs();
        AssertToolbarLayout(showLabels: false);
        SaveScreenshot("avalonia-compact");
    }

    [AvaloniaTest]
    public async Task Toolbar_ShouldRestoreLabelsAndActions_AfterOverflow()
    {
        await ShowRunAsync();

        _window.MinWidth = 0;
        _window.Width = 320;
        await WaitUntilAsync(() => Find<Button>("MoreActions").IsVisible);

        _window.Width = 1180;
        await WaitUntilAsync(() => !Find<Button>("MoreActions").IsVisible);
        AssertToolbarLayout(showLabels: true);
    }

    [AvaloniaTest]
    public async Task Tree_ShouldExpandAndCollapse_WithTheArrowKeys()
    {
        await _viewModel.OpenFilesAsync(["shop.slnx"]);
        await WaitUntilAsync(() => _viewModel.Tree.TestCount > 0);
        var group = _viewModel.Tree.Rows[2];
        _viewModel.SelectedNode = group;
        Dispatcher.UIThread.RunJobs();
        Find<ListBox>("TestList").ContainerFromItem(group)!.Focus();

        _window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        var expanded = group.IsExpanded;
        _window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);

        Assert.That(expanded, Is.True);
        Assert.That(group.IsExpanded, Is.False);
    }

    [AvaloniaTest]
    public async Task Tree_ShouldNameEachRowWithItsStatus_ForScreenReaders()
    {
        await _viewModel.OpenFilesAsync(["shop.slnx"]);
        await WaitUntilAsync(() => _viewModel.Tree.TestCount > 0);
        var row = _viewModel.Tree.Rows[0];
        Dispatcher.UIThread.RunJobs();

        var name = AutomationProperties.GetName(Find<ListBox>("TestList").ContainerFromItem(row)!);

        Assert.That(name, Is.EqualTo(row.AccessibleName));
    }

    [AvaloniaTest]
    public async Task Tree_ShouldSelectSeveralRows_UntilAnotherRowIsChosen()
    {
        await _viewModel.OpenFilesAsync(["shop.slnx"]);
        await WaitUntilAsync(() => _viewModel.Tree.TestCount > 0);
        var rows = _viewModel.Tree.Rows;
        var list = Find<ListBox>("TestList");
        _viewModel.SelectedNode = rows[0];
        Dispatcher.UIThread.RunJobs();
        list.ContainerFromItem(rows[0])!.Focus();

        _window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Shift);

        Assert.That(_viewModel.SelectedNodes, Is.EquivalentTo(new[] { rows[0], rows[1] }));
        Assert.That(_viewModel.SelectedNode, Is.SameAs(rows[1]));

        _viewModel.SelectedNode = rows[2];
        Dispatcher.UIThread.RunJobs();

        Assert.That(list.SelectedItems, Is.EqualTo(new[] { rows[2] }));
        Assert.That(_viewModel.SelectedNodes, Is.EqualTo(new[] { rows[2] }));
    }

    [AvaloniaTest]
    public async Task Details_ShouldBeBelowTheTree_WhenTheWindowIsVeryNarrow()
    {
        await ShowRunAsync();

        _window.Width = 560;
        await WaitUntilAsync(() => Find<ScrollViewer>("Scroll").Bounds.Width > 400);

        var tree = Find<ListBox>("TestList").TranslatePoint(default, _window);
        var details = Find<ScrollViewer>("Scroll").TranslatePoint(default, _window);
        Assert.That(details!.Value.Y, Is.GreaterThan(tree!.Value.Y));
        SaveScreenshot("avalonia-stacked");
    }

    [AvaloniaTest]
    public async Task Group_ShouldListItsFailedAndSlowestTests()
    {
        await ShowRunAsync();

        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];
        Dispatcher.UIThread.RunJobs();

        Assert.That(_viewModel.Details.HasFailedTests, Is.True);
        SaveScreenshot("avalonia-group");
    }

    [AvaloniaTest]
    public async Task Search_ShouldSuggestTheSyntaxWhileTyping()
    {
        await ShowRunAsync();
        var search = Find<TextBox>("SearchBox");
        var suggestions = Find<Popup>("SuggestionPopup");

        search.Focus();
        Dispatcher.UIThread.RunJobs();
        var keysShown = suggestions.IsOpen;
        SaveScreenshot("avalonia-search");

        _window.KeyTextInput("is:f");
        Dispatcher.UIThread.RunJobs();
        var valuesShown = suggestions.IsOpen;

        _window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.That(keysShown, Is.True);
        Assert.That(valuesShown, Is.True);
        Assert.That(_viewModel.SearchText, Is.EqualTo("is:failed "));
        Assert.That(suggestions.IsOpen, Is.False);
    }

    [AvaloniaTest]
    public async Task Settings_ShouldReplaceTheTests_UntilEscapeIsPressed()
    {
        await OpenTestsAsync();
        _viewModel.OpenSettings.Command.Execute(null);
        SaveScreenshot("avalonia-settings");
        Assert.That(Find<StackPanel>("Toolbar").IsEffectivelyVisible, Is.False);

        _window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.That(Find<StackPanel>("Toolbar").IsEffectivelyVisible, Is.True);
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldAddSelectAndCloseSessions_WithoutTakingMoreThanOneCompactRow()
    {
        await OpenTestsAsync();
        var first = _viewModel.SelectedSession;
        var add = Find<Button>("AddSessionButton");

        Click(add);
        var second = _viewModel.SelectedSession;
        var strip = Find<TabStrip>("SessionStrip");
        Click(strip.ContainerFromItem(first)!);

        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(2));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(first));
        Assert.That(strip.Bounds.Height, Is.EqualTo(28));
        Assert.That(AutomationProperties.GetName(strip.ContainerFromItem(second)!), Is.EqualTo(second.Name));

        Click(strip.ContainerFromItem(second)!, MouseButton.Middle);

        Assert.That(_viewModel.Sessions, Is.EqualTo(new[] { first }));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(first));
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldMatchTheMenuAndOuterContent_WithoutCrowdingTheToolbar([Values("Light", "Dark")] string theme)
    {
        _window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        await OpenTestsAsync();
        var tabs = Find<SessionTabsView>(null);
        var menu = Find<NativeMenuBar>("MenuBar");
        var selected = (TabStripItem)Find<TabStrip>("SessionStrip").ContainerFromItem(_viewModel.SelectedSession)!;
        var header = Find<Grid>("Header");

        await WaitUntilAsync(() => selected.Background is ISolidColorBrush tabBrush &&
            _window.Background is ISolidColorBrush windowBrush && tabBrush.Color == windowBrush.Color);

        Assert.That((tabs.Background as ISolidColorBrush)?.Color, Is.EqualTo((menu.Background as ISolidColorBrush)?.Color));
        Assert.That(tabs.TranslatePoint(default, _window)!.Value.X, Is.Zero);
        Assert.That(tabs.Bounds.Width, Is.EqualTo(_window.ClientSize.Width));
        Assert.That(tabs.TranslatePoint(default, _window)!.Value.Y,
            Is.EqualTo(menu.TranslatePoint(default, _window)!.Value.Y + menu.Bounds.Height));
        var headerOrigin = header.TranslatePoint(default, _window)!.Value;
        var topInset = headerOrigin.Y - (tabs.TranslatePoint(default, _window)!.Value.Y + tabs.Bounds.Height);
        Assert.That(topInset, Is.EqualTo(headerOrigin.X));
        Assert.That(topInset, Is.EqualTo(_window.ClientSize.Width - (headerOrigin.X + header.Bounds.Width)));
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldOpenTheDivider_OnlyBelowTheActiveTab([Values("Light", "Dark")] string theme)
    {
        _window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        await OpenTestsAsync();
        var strip = Find<TabStrip>("SessionStrip");
        var first = (TabStripItem)strip.ContainerFromItem(_viewModel.SelectedSession)!;
        Click(Find<Button>("AddSessionButton"));
        var active = (TabStripItem)strip.ContainerFromItem(_viewModel.SelectedSession)!;
        var divider = Find<Border>("TabDivider");
        var inactiveSegment = first.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "TabDividerSegment");
        var activeSegment = active.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "TabDividerSegment");

        var activeOutline = ((ISolidColorBrush)active.BorderBrush!).Color;
        var inactiveOutline = ((ISolidColorBrush)first.BorderBrush!).Color;
        var dividerColor = ((ISolidColorBrush)divider.Background!).Color;

        Assert.That(activeOutline, Is.EqualTo(dividerColor));
        Assert.That(activeOutline, Is.Not.EqualTo(inactiveOutline));
        Assert.That(inactiveSegment.IsVisible, Is.True);
        Assert.That(activeSegment.IsVisible, Is.False);
        Assert.That(inactiveSegment.Bounds.Width, Is.EqualTo(first.Bounds.Width));
        Assert.That(divider.TranslatePoint(default, _window)!.Value.X + divider.Bounds.Width, Is.EqualTo(_window.ClientSize.Width));
        Assert.That(divider.Bounds.Height, Is.GreaterThan(1));
        Assert.That(active.BorderThickness, Is.EqualTo(new Thickness(divider.Bounds.Height, divider.Bounds.Height, divider.Bounds.Height, 0)));

        Click(first);

        Assert.That(inactiveSegment.IsVisible, Is.False);
        Assert.That(activeSegment.IsVisible, Is.True);
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldCloseTheHoveredInactiveTab_WithoutSwitchingSessions()
    {
        await OpenTestsAsync();
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var selected = _viewModel.SelectedSession;
        var tab = Find<TabStrip>("SessionStrip").ContainerFromItem(first)!;
        _window.MouseMove(Center(tab));
        Dispatcher.UIThread.RunJobs();
        var close = tab.GetVisualDescendants().OfType<Button>().Single();

        Click(close);

        Assert.That(_viewModel.Sessions, Is.EqualTo(new[] { selected }));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(selected));
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldTargetTheRightClickedSession_WithoutSelectingIt()
    {
        await OpenTestsAsync();
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var selected = _viewModel.SelectedSession;
        var tab = Find<TabStrip>("SessionStrip").ContainerFromItem(first)!;

        Click(tab, MouseButton.Right);

        Assert.That(_viewModel.SelectedSession, Is.SameAs(selected));
        Assert.That(tab.ContextMenu, Is.Not.Null);
        var close = tab.ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Strings.ActionCloseSession));
        Assert.That(close.CommandParameter, Is.SameAs(first));
        tab.ContextMenu.Close();
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldRenameInline_AndCancelWithEscape()
    {
        await OpenTestsAsync();
        var session = _viewModel.SelectedSession;
        var tab = Find<TabStrip>("SessionStrip").ContainerFromItem(session)!;
        var name = tab.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == session.Name);

        Click(name);
        Click(name);
        Dispatcher.UIThread.RunJobs();
        var editor = tab.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.That(session.IsRenaming, Is.True);
        Assert.That(editor.IsFocused, Is.True);
        editor.Text = "Nightly";
        _window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.That(session.Name, Is.EqualTo("Nightly"));

        session.BeginRename();
        Dispatcher.UIThread.RunJobs();
        editor.Focus();
        editor.Text = "Discard this";
        _window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.That(session.Name, Is.EqualTo("Nightly"));
        Assert.That(session.IsRenaming, Is.False);
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldSwitchExactlyOnce_WithControlTabFromTheSearchBox()
    {
        await OpenTestsAsync();
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        _viewModel.NewSession.Command.Execute(null);
        var last = _viewModel.SelectedSession;
        Find<TextBox>("SearchBox").Focus();

        _window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Control);
        Assert.That(_viewModel.SelectedSession, Is.SameAs(first));
        _window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.That(_viewModel.SelectedSession, Is.SameAs(last));
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldReorderByDragging_WhilePreservingTheActiveSession()
    {
        await OpenTestsAsync();
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var second = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var selected = _viewModel.SelectedSession;
        var strip = Find<TabStrip>("SessionStrip");
        var start = Center(strip.ContainerFromItem(first)!);
        var end = Center(strip.ContainerFromItem(selected)!) + new Vector(20, 0);
        var selectionChanges = 0;
        _viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.SelectedSession))
            {
                selectionChanges++;
            }
        };

        _window.MouseDown(start, MouseButton.Left);
        _window.MouseMove(end);
        _window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.That(_viewModel.Sessions, Is.EqualTo(new[] { second, selected, first }));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(selected));
        Assert.That(selectionChanges, Is.Zero);
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldKeepHeaderWidthsStable_WhenHoveringSelectingOrStartingARun()
    {
        await OpenTestsAsync();
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var second = _viewModel.SelectedSession;
        var strip = Find<TabStrip>("SessionStrip");
        var firstTab = strip.ContainerFromItem(first)!;
        var secondTab = strip.ContainerFromItem(second)!;
        var widths = new[] { firstTab.Bounds.Width, secondTab.Bounds.Width };

        _window.MouseMove(Center(firstTab));
        Dispatcher.UIThread.RunJobs();
        Assert.That(new[] { firstTab.Bounds.Width, secondTab.Bounds.Width }, Is.EqualTo(widths));
        Click(firstTab);
        _viewModel.RunAll.Command.Execute(null);
        await WaitUntilAsync(() => first.IsRunning);

        Assert.That(new[] { firstTab.Bounds.Width, secondTab.Bounds.Width }, Is.EqualTo(widths));
    }

    [AvaloniaTest]
    public async Task Tabs_ShouldKeepThePlusButtonReachable_WhenNamesOverflow()
    {
        await OpenTestsAsync();
        for (var index = 0; index < 12; index++)
        {
            _viewModel.NewSession.Command.Execute(null);
            _viewModel.SelectedSession.Name = $"A very long session name {index}";
        }

        Dispatcher.UIThread.RunJobs();
        var add = Find<Button>("AddSessionButton");

        Assert.That(Center(add).X, Is.LessThan(_window.ClientSize.Width));
        Assert.That(Find<ScrollViewer>("SessionScroll").Extent.Width, Is.GreaterThan(Find<ScrollViewer>("SessionScroll").Viewport.Width));
        Click(add);
        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(14));
    }

    private async Task OpenTestsAsync()
    {
        await _viewModel.OpenFilesAsync(["shop.slnx"]);
        await WaitUntilAsync(() => _viewModel.Tree.TestCount > 0);
    }

    private Point Center(Control control)
    {
        return control.TranslatePoint(new Rect(control.Bounds.Size).Center, _window)!.Value;
    }

    private void Click(Control control, MouseButton button = MouseButton.Left)
    {
        Dispatcher.UIThread.RunJobs();
        var position = Center(control);
        _window.MouseMove(position);
        _window.MouseDown(position, button);
        _window.MouseUp(position, button);
        Dispatcher.UIThread.RunJobs();
    }

    private T Find<T>(string? name)
        where T : Control
    {
        Dispatcher.UIThread.RunJobs();

        return _window.GetVisualDescendants().OfType<T>().First(control => name is null || control.Name == name);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            Dispatcher.UIThread.RunJobs();

            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.Fail("The expected state was not reached.");
    }

    private async Task ShowRunAsync()
    {
        await _viewModel.OpenFilesAsync(["shop.slnx"]);
        await WaitUntilAsync(() => _viewModel.Tree.TestCount > 0);
        _viewModel.RunAll.Command.Execute(null);
        await WaitUntilAsync(() => _viewModel.Tree.GetCount(TestStatus.Failed) > 0);
        _viewModel.ExpandAll.Command.Execute(null);
        _viewModel.SelectedNode = _viewModel.Tree.Find(SampleEngine.Tests[2].Key);
        await WaitUntilAsync(() => _viewModel.Details.HasMessage);
    }

    private void AssertToolbarLayout(bool showLabels)
    {
        var toolbar = Find<StackPanel>("Toolbar");
        var buttons = toolbar.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToArray();

        var header = Find<Grid>("Header");
        var tabs = Find<SessionTabsView>(null);
        Assert.That(header.TranslatePoint(default, _window)!.Value.Y,
            Is.GreaterThanOrEqualTo(tabs.TranslatePoint(new Point(0, tabs.Bounds.Height), _window)!.Value.Y));
        Assert.That(toolbar.Bounds.Left, Is.Zero);
        Assert.That(toolbar.Bounds.Right, Is.LessThanOrEqualTo(Find<Grid>("Header").Bounds.Width));
        Assert.That(buttons, Has.Length.EqualTo(9));
        Assert.That(buttons.Select(button => button.Bounds.Height), Is.All.EqualTo(buttons[0].Bounds.Height));
        Assert.That(buttons.Select(button => button.TranslatePoint(new Rect(button.Bounds.Size).Center, toolbar)!.Value.Y),
            Is.All.EqualTo(toolbar.Bounds.Height / 2).Within(1));
        Assert.That(buttons.Select(button => button.Command), Does.Not.Contain(_viewModel.Open.Command));
        var labels = toolbar.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible);
        Assert.That(labels.Count(), Is.EqualTo(showLabels ? 3 : 0));
    }

    private void SaveScreenshot(string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = _window.CaptureRenderedFrame();
        Assert.That(frame, Is.Not.Null);
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));
        frame!.Save(Path.Combine(directory.FullName, $"{name}.png"), new PngBitmapEncoderOptions());
    }
}
