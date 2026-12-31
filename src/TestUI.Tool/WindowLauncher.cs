using System.Diagnostics;

using TestUI.Hosting;

namespace TestUI.Tool;

/// <summary>Starts the application so that it outlives the command and its terminal.</summary>
internal static class WindowLauncher
{
    /// <exception cref="FileNotFoundException">The package does not contain the application.</exception>
    public static void Start(LaunchRequest request)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "window");

        if (OperatingSystem.IsWindows())
        {
            // The shell starts the application without the handles of the terminal, which would otherwise wait for it.
            var startInfo = new ProcessStartInfo(Find(directory, "TestUI.WinUI.exe"), request.Arguments) { UseShellExecute = true, WorkingDirectory = request.WorkingDirectory };
            Process.Start(startInfo)?.Dispose();
            return;
        }

        // nohup keeps the application alive when the terminal closes. A NuGet package does not keep the permission to
        // execute, so the application is started with dotnet.
        const string Script = "nohup dotnet \"$0\" \"$@\" >/dev/null 2>&1 &";
        var shell = new ProcessStartInfo("/bin/sh", ["-c", Script, Find(directory, "TestUI.Avalonia.dll"), .. request.Arguments]) { WorkingDirectory = request.WorkingDirectory };
        using var process = Process.Start(shell);
        process?.WaitForExit();
    }

    private static string Find(string directory, string file)
    {
        var path = Path.Combine(directory, file);

        return File.Exists(path) ? path : throw new FileNotFoundException($"{path} is missing. Install dotnet-testui again.");
    }
}
