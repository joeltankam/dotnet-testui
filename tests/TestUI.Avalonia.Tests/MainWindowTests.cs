using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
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
    public void Settings_ShouldReplaceTheTests_UntilEscapeIsPressed()
    {
        _viewModel.OpenSettings.Command.Execute(null);
        SaveScreenshot("avalonia-settings");
        Assert.That(Find<StackPanel>("Toolbar").IsEffectivelyVisible, Is.False);

        _window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.That(Find<StackPanel>("Toolbar").IsEffectivelyVisible, Is.True);
    }

    private T Find<T>(string name)
        where T : Control
    {
        Dispatcher.UIThread.RunJobs();

        return _window.GetVisualDescendants().OfType<T>().First(control => control.Name == name);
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

        Assert.That(Find<Grid>("Header").Bounds.Top, Is.GreaterThanOrEqualTo(Find<NativeMenuBar>("MenuBar").Bounds.Bottom));
        Assert.That(toolbar.Bounds.Left, Is.Zero);
        Assert.That(toolbar.Bounds.Right, Is.LessThan(Find<Button>("SettingsButton").Bounds.Left));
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
