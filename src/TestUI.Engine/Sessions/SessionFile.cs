using System.Text.Json;
using System.Text.Json.Serialization;

using TestUI.Contracts;

namespace TestUI.Engine.Sessions;

/// <summary>
/// A saved session. Paths are written as they are, with the folder of the file: when the file is read from another
/// folder, for example in the clone of a teammate, the paths under the first folder are moved to the second one.
/// </summary>
internal sealed record SessionFile(string Name, SessionOptions Options, IReadOnlyList<string> Sources, IReadOnlyList<TestDetails> Results)
{
    public const string Extension = ".testuisession";

    private const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    /// <summary>Folder of the file when it was written.</summary>
    public string Folder { get; init; } = string.Empty;

    public static bool IsSessionFile(string path)
    {
        return Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);
    }

    public static async Task WriteAsync(string path, SessionFile file, CancellationToken cancellationToken)
    {
        var stream = File.Create(path);

        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, file with { Folder = GetFolder(path) }, SessionFileJsonContext.Default.SessionFile, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <exception cref="InvalidDataException">The file is not a session file of this version.</exception>
    public static async Task<SessionFile> ReadAsync(string path, CancellationToken cancellationToken)
    {
        SessionFile? file;
        var stream = File.OpenRead(path);

        await using (stream.ConfigureAwait(false))
        {
            try
            {
                file = await JsonSerializer.DeserializeAsync(stream, SessionFileJsonContext.Default.SessionFile, cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Not a session file: {exception.Message}", exception);
            }
        }

        if (file is null || file.Version != CurrentVersion)
        {
            throw new InvalidDataException($"Not a session file of version {CurrentVersion}.");
        }

        return new PathMover(file.Folder, GetFolder(path)).Move(file);
    }

    private static string GetFolder(string path)
    {
        return Path.GetDirectoryName(Path.GetFullPath(path))!;
    }

    /// <summary>Replaces the folder at the start of paths, and their separators for the current system.</summary>
    private readonly struct PathMover(string from, string to)
    {
        private readonly string _from = from.TrimEnd('/', '\\');
        private readonly string _to = to.TrimEnd('/', '\\');

        public SessionFile Move(SessionFile file)
        {
            if (_from.Length == 0 || string.Equals(_from, _to, StringComparison.Ordinal))
            {
                return file;
            }

            return file with
            {
                Sources = [.. file.Sources.Select(MovePath)],
                Results = [.. file.Results.Select(Move)],
            };
        }

        private TestDetails Move(TestDetails details)
        {
            var test = details.Test;
            var key = new TestKey(new ModuleKey(MovePath(test.Key.Module.Value)), test.Key.Uid);

            return details with
            {
                Test = test with { Key = key, Location = test.Location is { } location ? location with { File = MovePath(location.File) } : null },
                StackTrace = details.StackTrace?.Replace(_from, _to, StringComparison.Ordinal),
            };
        }

        private string MovePath(string path)
        {
            if (path.Length <= _from.Length || !path.StartsWith(_from, StringComparison.Ordinal) || path[_from.Length] is not ('/' or '\\'))
            {
                return path;
            }

            return _to + path[_from.Length..].Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(SessionFile))]
internal sealed partial class SessionFileJsonContext : JsonSerializerContext;
