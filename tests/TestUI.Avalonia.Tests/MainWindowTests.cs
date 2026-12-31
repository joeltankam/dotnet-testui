using Avalonia;
using Avalonia.Controls;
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
        _viewModel = new MainViewModel(new SampleEngine(), _window, TimeProvider.System);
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
        Assert.That(_window.FindControl<SelectableTextBlock>("DetailsMessage")!.Text, Is.EqualTo("The total does not include taxes."));
        SaveScreenshot($"avalonia-{theme.ToLowerInvariant()}");
    }

    [AvaloniaTest]
    public async Task Toolbar_ShouldShowOnlyIcons_WhenTheWindowIsNarrow()
    {
        await ShowRunAsync();
        Assert.That(GetToolbarLabels(), Does.Contain("Run all"));

        _window.Width = 640;
        await WaitUntilAsync(() => GetToolbarLabels().Count == 0);

        Assert.That(_window.FindControl<StackPanel>("Toolbar")!.GetVisualDescendants().OfType<PathIcon>().Count(), Is.EqualTo(7));
        SaveScreenshot("avalonia-compact");
    }

    [AvaloniaTest]
    public async Task Tree_ShouldExpandAndCollapse_WithTheArrowKeys()
    {
        await _viewModel.OpenFilesAsync(["shop.slnx"]);
        await WaitUntilAsync(() => _viewModel.Tree.TestCount > 0);
        var group = _viewModel.Tree.Rows[2];
        _viewModel.SelectedNode = group;
        Dispatcher.UIThread.RunJobs();
        _window.FindControl<ListBox>("TestList")!.ContainerFromItem(group)!.Focus();

        _window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        var expanded = group.IsExpanded;
        _window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);

        Assert.That(expanded, Is.True);
        Assert.That(group.IsExpanded, Is.False);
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

    private List<string?> GetToolbarLabels()
    {
        return [.. _window.FindControl<StackPanel>("Toolbar")!.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text)];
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
