using TestUI.Contracts;

namespace TestUI.Engine.Sessions;

/// <summary>Keeps the results of a session. Large outputs are moved to temporary files.</summary>
internal sealed class ResultStore : IDisposable
{
    internal const int LargeOutputLength = 64 * 1024;

    private readonly Dictionary<TestKey, StoredResult> _results = [];
    private string? _directory;

    public async Task SetAsync(TestDetails details, CancellationToken cancellationToken)
    {
        string? file = null;

        if (details.StandardOutput is { Length: > LargeOutputLength } output)
        {
            _directory ??= Directory.CreateTempSubdirectory("testui-").FullName;
            file = _results.GetValueOrDefault(details.Test.Key).OutputFile ?? Path.Combine(_directory, Path.GetRandomFileName());
            await File.WriteAllTextAsync(file, output, cancellationToken).ConfigureAwait(false);
            details = details with { StandardOutput = null };
        }

        _results[details.Test.Key] = new StoredResult(details, file);
    }

    public async Task<TestDetails?> GetAsync(TestKey test, CancellationToken cancellationToken)
    {
        if (!_results.TryGetValue(test, out var stored))
        {
            return null;
        }

        return stored.OutputFile is null
            ? stored.Details
            : stored.Details with { StandardOutput = await File.ReadAllTextAsync(stored.OutputFile, cancellationToken).ConfigureAwait(false) };
    }

    public async Task<IReadOnlyList<TestDetails>> GetAllAsync(CancellationToken cancellationToken)
    {
        var results = new List<TestDetails>(_results.Count);

        foreach (var test in _results.Keys)
        {
            results.Add((await GetAsync(test, cancellationToken).ConfigureAwait(false))!);
        }

        return results;
    }

    public void Dispose()
    {
        if (_directory is null)
        {
            return;
        }

        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // The system cleans its temporary folder. Failing to do it here is harmless.
        }
    }

    private readonly record struct StoredResult(TestDetails Details, string? OutputFile);
}
