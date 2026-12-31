// Checks the packaged tool on the current system: creates the packages, installs the tool in a temporary folder, runs
// it twice on the samples, and checks that one window is open. Saves a picture of the screen to artifacts/screenshots.
//   dotnet run eng/smoke.cs
//   dotnet run eng/smoke.cs -- --packages <folder>    tries existing packages

#:property PublishAot=false

using System.Diagnostics;
using System.Runtime.InteropServices;

var root = Path.GetFullPath(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, ".."));
var architecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
var system = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
var directory = Directory.CreateTempSubdirectory("testui-smoke-").FullName;
var packages = args is ["--packages", var folder] ? Path.GetFullPath(folder) : Path.Combine(root, "artifacts", "package", "release");
var samples = Path.Combine(root, "samples");

if (args.Length == 0)
{
    Run(root, "dotnet", "run", Path.Combine(root, "eng", "pack.cs"), "--", $"{system}-{architecture}");
}

// The packages folder of the user could contain an older build of the same version.
Environment.SetEnvironmentVariable("NUGET_PACKAGES", Path.Combine(directory, "packages"));
File.WriteAllText(Path.Combine(directory, "nuget.config"), $"""
    <configuration><packageSources><clear /><add key="local" value="{packages}" /></packageSources></configuration>
    """);
Run(directory, "dotnet", "tool", "install", "dotnet-testui", "--prerelease", "--tool-path", directory, "--configfile", Path.Combine(directory, "nuget.config"));
Environment.SetEnvironmentVariable("NUGET_PACKAGES", null);
Environment.SetEnvironmentVariable("PATH", $"{directory}{Path.PathSeparator}{Environment.GetEnvironmentVariable("PATH")}");

var watch = Stopwatch.StartNew();
Run(samples, "dotnet", "testui", "NUnitSample");
Console.WriteLine($"The command returned after {watch.ElapsedMilliseconds} ms.");
Thread.Sleep(TimeSpan.FromSeconds(30));
var first = FindWindows();
Capture(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "artifacts", "screenshots")).FullName, $"tool-{system}.png"));

Run(samples, "dotnet", "testui", "TUnitSample");
Thread.Sleep(TimeSpan.FromSeconds(5));
var second = FindWindows();
second.ForEach(process => process.Kill(entireProcessTree: true));

if (first.Count != 1 || second.Count != 1)
{
    Console.Error.WriteLine($"Expected one window after each launch, but found {first.Count} and {second.Count}.");
    return 1;
}

Console.WriteLine("The tool works.");
return 0;

List<Process> FindWindows()
{
    if (OperatingSystem.IsWindows())
    {
        return [.. Process.GetProcessesByName("TestUI.WinUI").Where(process => process.MainModule!.FileName.StartsWith(directory, StringComparison.OrdinalIgnoreCase))];
    }

    // Started as "dotnet .../TestUI.Avalonia.dll", so the name of the process does not help.
    using var search = Process.Start(new ProcessStartInfo("pgrep", ["-f", $"{directory}.*TestUI.Avalonia.dll"]) { RedirectStandardOutput = true })!;
    var output = search.StandardOutput.ReadToEnd();
    search.WaitForExit();

    return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(id => Process.GetProcessById(int.Parse(id)))];
}

void Capture(string path)
{
    const string Script = """
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $s = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $b = New-Object System.Drawing.Bitmap $s.Width, $s.Height
        [System.Drawing.Graphics]::FromImage($b).CopyFromScreen($s.Location, [System.Drawing.Point]::Empty, $s.Size)
        $b.Save($env:SCREENSHOT)
        """;
    Environment.SetEnvironmentVariable("SCREENSHOT", path);
    var (command, arguments) = system switch
    {
        "win" => ("powershell", new[] { "-NoProfile", "-Command", Script }),
        "osx" => ("screencapture", ["-x", path]),
        _ => ("import", ["-window", "root", path]),
    };

    try
    {
        using var process = Process.Start(command, arguments);
        process.WaitForExit();
    }
    catch (System.ComponentModel.Win32Exception)
    {
        // The picture is only for people. Its tool can be missing.
        Console.WriteLine($"{command} is not installed: no picture.");
    }
}

static void Run(string workingDirectory, string command, params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo(command, arguments) { WorkingDirectory = workingDirectory })!;
    process.WaitForExit();

    if (process.ExitCode != 0)
    {
        Console.Error.WriteLine($"{command} {string.Join(' ', arguments)} failed with exit code {process.ExitCode}.");
        Environment.Exit(process.ExitCode);
    }
}
