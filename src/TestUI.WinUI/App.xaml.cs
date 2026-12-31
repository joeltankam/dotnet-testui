using Microsoft.UI.Xaml;

using TestUI.Hosting;

namespace TestUI.WinUI;

/// <summary>The WinUI application. Public, like the part of the class that the XAML compiler generates.</summary>
public sealed partial class App : Application
{
    private MainWindow? _window;

    /// <summary>Creates the application.</summary>
    public App()
    {
        CrashLog.Start();
        UnhandledException += (_, e) => CrashLog.Write(e.Exception);
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var request = new LaunchRequest(Environment.CurrentDirectory, [.. Environment.GetCommandLineArgs().Skip(1)]);
        _window = new MainWindow(request);
        _window.Activate();
    }
}
