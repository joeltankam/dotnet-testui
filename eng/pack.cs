// Creates the packages of the dotnet-testui tool in artifacts/package/release:
//   dotnet run eng/pack.cs                 every system. Needs Windows, because WinUI only builds there
//   dotnet run eng/pack.cs -- osx-arm64    only the given systems, to try them
//   --version 1.2.0                        with this version, instead of the one for development

#:property PublishAot=false

using System.Diagnostics;

string[] all = ["win-x64", "win-arm64", "osx-arm64", "osx-x64", "linux-x64", "linux-arm64"];
var systems = args.ToList();
var option = systems.IndexOf("--version");

if (option >= 0)
{
    // As a variable, it also reaches the application, which is published by another process.
    Environment.SetEnvironmentVariable("Version", systems[option + 1]);
    systems.RemoveRange(option, 2);
}

if (systems.Count == 0)
{
    systems.AddRange(all);
}

var project = Path.GetFullPath(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "..", "src", "TestUI.Tool"));

// One after the other: each package publishes another application into the same folders.
foreach (var system in systems)
{
    Console.WriteLine($"Packing {system}");
    Run("pack", project, "-c", "Release", "-r", system);
}

// The package that users install. It only tells NuGet which of the others to download.
Console.WriteLine("Packing the main package");
Run("pack", project, "-c", "Release", "-p:CreateRidSpecificToolPackages=false");

static void Run(params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo("dotnet", [.. arguments, "--nologo", "-v", "q"]))!;
    process.WaitForExit();

    if (process.ExitCode != 0)
    {
        Environment.Exit(process.ExitCode);
    }
}
