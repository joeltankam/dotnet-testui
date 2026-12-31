using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

using TestUI.Contracts;
using TestUI.Presentation;

namespace TestUI.Hosting;

/// <summary>Finds and starts Visual Studio Code and its variants, Rider and Visual Studio.</summary>
public sealed class CodeEditorLauncher : ICodeEditorLauncher
{
    internal const string DefaultApp = "default";

    private const string VisualStudio = "visualstudio";
    private const string Rider = "rider";
    private const string VSCode = "vscode";

    private static readonly CodeVariant[] _codeVariants =
    [
        new(VSCode, "Visual Studio Code", "Microsoft VS Code", "Code.exe", "code"),
        new("vscode-insiders", "Visual Studio Code Insiders", "Microsoft VS Code Insiders", "Code - Insiders.exe", "code-insiders"),
        new("cursor", "Cursor", "cursor", "Cursor.exe", "cursor"),
    ];

    private readonly Task<Dictionary<string, Installation>> _installations = Task.Run(FindInstallationsAsync);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CodeEditor>> FindEditorsAsync()
    {
        var installations = await _installations.ConfigureAwait(false);
        var host = GetHostingEditor(Environment.GetEnvironmentVariable);

        return
        [
            .. installations.OrderByDescending(pair => pair.Key == host).Select(pair => new CodeEditor(pair.Key, pair.Value.Name)),
            new CodeEditor(DefaultApp, Strings.EditorDefaultApp),
        ];
    }

    /// <inheritdoc />
    public async Task OpenAsync(string editor, SourceLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        var installations = await _installations.ConfigureAwait(false);
        var start = installations.TryGetValue(editor, out var installation)
            ? new ProcessStartInfo(installation.Executable, GetArguments(editor, location))
            : new ProcessStartInfo(location.File) { UseShellExecute = true };

        if (!start.UseShellExecute)
        {
            // Set in some terminals of Visual Studio Code. With it, the editor would start as a script engine.
            start.Environment.Remove("ELECTRON_RUN_AS_NODE");
        }

        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }

    internal static IReadOnlyList<string> GetArguments(string editor, SourceLocation location)
    {
        var line = location.Line.ToString(CultureInfo.InvariantCulture);

        return editor switch
        {
            VisualStudio => ["/Edit", location.File, "/Command", $"Edit.GoTo {line}"],
            Rider => ["--line", line, location.File],
            _ => ["--goto", $"{location.File}:{line}"],
        };
    }

    /// <summary>Finds the editor whose terminal started TestUI.</summary>
    internal static string? GetHostingEditor(Func<string, string?> getVariable)
    {
        if (getVariable("TERM_PROGRAM") == "vscode")
        {
            return getVariable("CURSOR_TRACE_ID") is not null ? "cursor"
                : getVariable("TERM_PROGRAM_VERSION")?.EndsWith("-insider", StringComparison.Ordinal) is true ? "vscode-insiders"
                : VSCode;
        }

        return getVariable("TERMINAL_EMULATOR") == "JetBrains-JediTerm" ? Rider
            : getVariable("VSAPPIDNAME") is not null ? VisualStudio
            : null;
    }

    private static async Task<Dictionary<string, Installation>> FindInstallationsAsync()
    {
        var found = new Dictionary<string, Installation>(StringComparer.Ordinal);

        if (await FindVisualStudioAsync().ConfigureAwait(false) is { } visualStudio)
        {
            found[VisualStudio] = new Installation("Visual Studio", visualStudio);
        }

        if (FindRider() is { } rider)
        {
            found[Rider] = new Installation("JetBrains Rider", rider);
        }

        foreach (var variant in _codeVariants)
        {
            if (FindCode(variant) is { } executable)
            {
                found[variant.Id] = new Installation(variant.Name, executable);
            }
        }

        return found;
    }

    private static string? FindCode(CodeVariant variant)
    {
        if (OperatingSystem.IsWindows())
        {
            // Not the "code" command: it is a script, which cannot be started safely with a path as argument.
            return FindFile(
                Path.Combine(GetFolder(Environment.SpecialFolder.LocalApplicationData), "Programs", variant.Folder, variant.Executable),
                Path.Combine(GetFolder(Environment.SpecialFolder.ProgramFiles), variant.Folder, variant.Executable));
        }

        var bundled = Path.Combine($"{variant.Name}.app", "Contents", "Resources", "app", "bin", variant.Command);

        return FindOnPath(variant.Command)
            ?? (OperatingSystem.IsMacOS() ? FindFile(Path.Combine("/Applications", bundled), Path.Combine(GetFolder(Environment.SpecialFolder.UserProfile), "Applications", bundled)) : null);
    }

    private static string? FindRider()
    {
        var local = GetFolder(Environment.SpecialFolder.LocalApplicationData);

        if (OperatingSystem.IsWindows())
        {
            var executable = Path.Combine("bin", "rider64.exe");
            var jetBrains = Path.Combine(GetFolder(Environment.SpecialFolder.ProgramFiles), "JetBrains");

            return FindFile(
            [
                Path.Combine(local, "Programs", "Rider", executable),
                .. FindFolders(jetBrains, "*Rider*").Concat(FindFolders(Path.Combine(local, "Programs"), "*Rider*")).Select(folder => Path.Combine(folder, executable)),
            ]);
        }

        if ((FindOnPath("rider") ?? FindOnPath("rider.sh")) is { } command)
        {
            return command;
        }

        return OperatingSystem.IsMacOS()
            ? FindFile("/Applications/Rider.app/Contents/MacOS/rider", Path.Combine(GetFolder(Environment.SpecialFolder.UserProfile), "Applications/Rider.app/Contents/MacOS/rider"))
            : FindFile(Path.Combine(local, "JetBrains/Toolbox/scripts/rider"), Path.Combine(local, "JetBrains/Toolbox/apps/rider/bin/rider.sh"), "/snap/bin/rider");
    }

    private static async Task<string?> FindVisualStudioAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var locator = Path.Combine(GetFolder(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");

        if (!File.Exists(locator))
        {
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(locator, ["-latest", "-prerelease", "-property", "productPath"]) { RedirectStandardOutput = true, CreateNoWindow = true });
            var path = (await process!.StandardOutput.ReadToEndAsync().ConfigureAwait(false)).Trim();

            // The build tools have the same installer, but no editor.
            return Path.GetFileName(path).Equals("devenv.exe", StringComparison.OrdinalIgnoreCase) ? path : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    private static string GetFolder(Environment.SpecialFolder folder)
    {
        return Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
    }

    private static string? FindFile(params IEnumerable<string> candidates)
    {
        return candidates.FirstOrDefault(File.Exists);
    }

    private static IEnumerable<string> FindFolders(string parent, string pattern)
    {
        return Directory.Exists(parent) ? Directory.EnumerateDirectories(parent, pattern).OrderDescending(StringComparer.OrdinalIgnoreCase) : [];
    }

    private static string? FindOnPath(string command)
    {
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        return FindFile(folders.Select(folder => Path.Combine(folder, command)));
    }

    private sealed record Installation(string Name, string Executable);

    private sealed record CodeVariant(string Id, string Name, string Folder, string Executable, string Command);
}
