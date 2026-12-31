using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

using TestUI.Hosting;

namespace TestUI.Desktop;

/// <summary>The Avalonia application.</summary>
internal sealed class App : Application
{
    public override void Initialize()
    {
        CrashLog.Start();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var host = AppHost.Start(window, new LaunchRequest(Environment.CurrentDirectory, desktop.Args ?? []), window.BringToFront);
            window.DataContext = host.ViewModel;
            window.Host = host;
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
