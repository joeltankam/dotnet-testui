// Turns the template into your project, then removes itself. Run once:
//   dotnet run eng/init-template.cs -- <Name> [--author <author>] [--company <company>] [--dry-run]

#:property PublishAot=false

using System.Diagnostics;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

const string Placeholder = "Component";
const string Usage = "Usage: dotnet run eng/init-template.cs -- <Name> [--author <author>] [--company <company>] [--dry-run]";

string? name = null;
string? author = null;
string? company = null;
var dryRun = false;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--dry-run":
            dryRun = true;
            break;
        case "--author" when i + 1 < args.Length:
            author = args[++i];
            break;
        case "--company" when i + 1 < args.Length:
            company = args[++i];
            break;
        case var value when name is null && !value.StartsWith('-'):
            name = value;
            break;
        default:
            return Fail($"Unexpected argument '{args[i]}'.\n{Usage}");
    }
}

if (name is null)
{
    return Fail(Usage);
}

if (!Regex.IsMatch(name, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*$") || name == Placeholder || name.StartsWith($"{Placeholder}.", StringComparison.Ordinal))
{
    return Fail($"'{name}' is not a usable name. Use a namespace-like name such as Contoso.Billing.");
}

var scriptDirectory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var root = Path.GetFullPath(Path.Combine(scriptDirectory, ".."));

if (!File.Exists(Path.Combine(root, $"{Placeholder}.slnx")))
{
    return Fail($"{Placeholder}.slnx not found: the template has already been renamed.");
}

// Only the template's own project and solution names: a bare "Component" would also hit System.ComponentModel.
var token = new Regex($@"(?<![\w.]){Placeholder}(?=\.(?:Api|Core|slnx))");
var entries = Walk(new DirectoryInfo(root)).ToList();

foreach (var file in entries.OfType<FileInfo>())
{
    Rewrite(file);
}

// Children come before their parent directory, so earlier renames do not invalidate later paths.
foreach (var entry in entries)
{
    var newName = token.Replace(entry.Name, name);

    if (newName == entry.Name)
    {
        continue;
    }

    Console.WriteLine($"rename  {Path.GetRelativePath(root, entry.FullName)} -> {newName}");

    if (dryRun)
    {
        continue;
    }

    var target = Path.Combine(Path.GetDirectoryName(entry.FullName)!, newName);

    if (entry is DirectoryInfo)
    {
        Directory.Move(entry.FullName, target);
    }
    else
    {
        File.Move(entry.FullName, target);
    }
}

if (dryRun)
{
    Console.WriteLine("Dry run: nothing was changed.");
    return 0;
}

Directory.Delete(Path.Combine(root, "eng"), recursive: true);

// The new name can change the order of using directives.
if (Run("restore", $"{name}.slnx") != 0 || Run("format", $"{name}.slnx", "--no-restore") != 0)
{
    return Fail($"Renamed, but formatting failed. Run 'dotnet format {name}.slnx' once the cause is fixed.");
}

Console.WriteLine($"Done. Next: dotnet build {name}.slnx, review the diff and choose a license.");
return 0;

int Run(params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = root })!;
    process.WaitForExit();

    return process.ExitCode;
}

void Rewrite(FileInfo file)
{
    var bytes = File.ReadAllBytes(file.FullName);

    if (bytes.Contains((byte)0))
    {
        return;
    }

    var hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
    var original = Encoding.UTF8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
    var text = token.Replace(original, name);

    switch (Path.GetRelativePath(root, file.FullName))
    {
        case "README.md":
            text = Regex.Replace(text, @"<!-- template:start -->.*?<!-- template:end -->(\r?\n){0,2}", string.Empty, RegexOptions.Singleline);
            text = Regex.Replace(text, $@"^# {Placeholder}(?=\r?$)", _ => $"# {name}", RegexOptions.Multiline);
            break;
        case "Directory.Build.props":
            text = SetProperty(text, "Authors", author);
            text = SetProperty(text, "Company", company);
            break;
    }

    if (text == original)
    {
        return;
    }

    Console.WriteLine($"update  {Path.GetRelativePath(root, file.FullName)}");

    if (!dryRun)
    {
        File.WriteAllText(file.FullName, text, new UTF8Encoding(hasBom));
    }
}

IEnumerable<FileSystemInfo> Walk(DirectoryInfo directory)
{
    foreach (var entry in directory.EnumerateFileSystemInfos())
    {
        var skipped = entry.Name is ".git" or ".vs" or ".idea" or "artifacts" or "bin" or "obj" or "node_modules"
            || (entry.Name == "eng" && directory.FullName == root)
            || entry.LinkTarget is not null;

        if (skipped)
        {
            continue;
        }

        if (entry is DirectoryInfo child)
        {
            foreach (var descendant in Walk(child))
            {
                yield return descendant;
            }
        }

        yield return entry;
    }
}

static string SetProperty(string xml, string property, string? value)
{
    if (value is null)
    {
        return xml;
    }

    return Regex.Replace(xml, $"<{property}>[^<]*</{property}>", _ => $"<{property}>{SecurityElement.Escape(value)}</{property}>");
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
