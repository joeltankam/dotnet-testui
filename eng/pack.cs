// Creates the packages of the dotnet-testui tool in artifacts/package/release:
//   dotnet run eng/pack.cs                 every system. Needs Windows, because WinUI only builds there
//   dotnet run eng/pack.cs -- osx-arm64    only the given systems, to try them
//   --version 1.2.0                        with this version, instead of the one for development

#:property PublishAot=false

using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;

string[] all = ["win-x64", "win-arm64", "osx-arm64", "osx-x64", "linux-x64", "linux-arm64"];
var systems = args.ToList();
var option = systems.IndexOf("--version");
string? version = null;

if (option >= 0)
{
    if (option + 1 == systems.Count || string.IsNullOrWhiteSpace(systems[option + 1]))
    {
        Console.Error.WriteLine("Specify a version after --version.");
        return 1;
    }

    // As a variable, it also reaches the application, which is published by another process.
    version = systems[option + 1];
    Environment.SetEnvironmentVariable("Version", version);
    systems.RemoveRange(option, 2);
}

if (systems.Count == 0)
{
    systems.AddRange(all);
}

var root = Path.GetFullPath(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, ".."));
var project = Path.Combine(root, "src", "TestUI.Tool");

// One after the other: each package publishes another application into the same folders.
foreach (var system in systems)
{
    Console.WriteLine($"Packing {system}");
    Run("pack", project, "-c", "Release", "-r", system);
}

// The package that users install. It only tells NuGet which of the others to download.
Console.WriteLine("Packing the main package");
Run("pack", project, "-c", "Release", "-p:CreateRidSpecificToolPackages=false");

if (version is not null)
{
    var packages = Path.Combine(root, "artifacts", "package", "release");
    var manifest = VerifyPackage(packages, version);
    var runtimes = manifest.Descendants("RuntimeIdentifierPackage").ToDictionary(
        element => element.Attribute("RuntimeIdentifier")?.Value ?? throw new InvalidDataException("Missing runtime identifier."),
        element => element.Attribute("Id")?.Value);

    if (runtimes.Count != all.Length || all.Any(system => runtimes.GetValueOrDefault(system) != $"dotnet-testui.{system}"))
    {
        throw new InvalidDataException("The main package must reference exactly the runtime packages built by eng/pack.cs.");
    }

    foreach (var system in systems)
    {
        VerifyPackage(packages, version, system);
    }
}

return 0;

static XElement VerifyPackage(string packages, string version, string? system = null)
{
    var id = system is null ? "dotnet-testui" : $"dotnet-testui.{system}";
    var name = $"{id}.{version}.nupkg";
    using var archive = ZipFile.OpenRead(Path.Combine(packages, name));

    ZipArchiveEntry Require(string path) => archive.GetEntry(path) is { Length: > 0 } entry
        ? entry : throw new InvalidDataException($"{name}: missing or empty {path}.");

    foreach (var file in new[] { "README.md", "icon.png", "LICENSE", "THIRD-PARTY-NOTICES.md" })
    {
        Require(file);
    }

    using var spec = Require($"{id}.nuspec").Open();
    var metadata = XElement.Load(spec).Elements().Single(element => element.Name.LocalName == "metadata");
    var ns = metadata.Name.Namespace;
    if (metadata.Element(ns + "id")?.Value != id || metadata.Element(ns + "version")?.Value != version)
    {
        throw new InvalidDataException($"{name}: unexpected package ID or version.");
    }

    var tools = system is null ? "tools/any/any" : $"tools/net10.0/{system}";
    if (system is not null)
    {
        Require($"{tools}/TestUI.Tool.dll");
        var window = system.StartsWith("win-", StringComparison.Ordinal) ? "TestUI.WinUI.exe" : "TestUI.Avalonia.dll";
        Require($"{tools}/window/{window}");
    }

    using var settings = Require($"{tools}/DotnetToolSettings.xml").Open();
    var manifest = XElement.Load(settings);
    var command = manifest.Descendants("Command").Single();
    if ((string?)command.Attribute("Name") != "dotnet-testui")
    {
        throw new InvalidDataException($"{name}: expected the dotnet-testui command.");
    }

    if (system is not null)
    {
        Require($"{tools}/{command.Attribute("EntryPoint")?.Value}");
    }

    Console.WriteLine($"Verified {name}");
    return manifest;
}

static void Run(params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo("dotnet", [.. arguments, "--nologo", "-v", "q"]))!;
    process.WaitForExit();

    if (process.ExitCode != 0)
    {
        Environment.Exit(process.ExitCode);
    }
}
