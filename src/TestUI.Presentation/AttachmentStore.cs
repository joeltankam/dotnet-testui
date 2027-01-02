using CommunityToolkit.Mvvm.Input;

using TestUI.Contracts;
using TestUI.Presentation.Tree;

namespace TestUI.Presentation;

/// <summary>A file that a run produced, such as a screenshot or a report.</summary>
/// <param name="Name">Name to display.</param>
/// <param name="Path">Full path of the file.</param>
/// <param name="Open">Opens the file with its default application.</param>
public sealed record Attachment(string Name, string Path, IRelayCommand Open);

/// <summary>The files of the last run of each test, and the files of each module that belong to no test.</summary>
/// <param name="open">Opens a file.</param>
internal sealed class AttachmentStore(Func<string, Task> open)
{
    private readonly Dictionary<TestKey, List<Attachment>> _tests = [];
    private readonly Dictionary<ModuleKey, List<Attachment>> _modules = [];

    /// <summary>Keeps a file, once.</summary>
    public void Add(ArtifactProduced artifact)
    {
        var files = artifact.Test is { } test ? GetOrAdd(_tests, test) : GetOrAdd(_modules, artifact.Module);

        if (!files.Exists(file => file.Path == artifact.Path))
        {
            files.Add(new Attachment(artifact.Name, artifact.Path, new AsyncRelayCommand(() => open(artifact.Path))));
        }
    }

    /// <summary>Shares file references, but not mutable lists, with a duplicated session.</summary>
    public void CopyTo(AttachmentStore target)
    {
        foreach (var (test, files) in _tests)
        {
            target._tests[test] = [.. files];
        }

        foreach (var (module, files) in _modules)
        {
            target._modules[module] = [.. files];
        }
    }

    /// <summary>Forgets the files of tests that run again.</summary>
    public void ForgetTests(IEnumerable<TestKey> tests)
    {
        if (_tests.Count == 0)
        {
            return;
        }

        foreach (var test in tests)
        {
            _tests.Remove(test);
        }
    }

    /// <summary>Forgets the files of a module that runs again.</summary>
    public void ForgetModule(ModuleKey module)
    {
        _modules.Remove(module);
    }

    /// <summary>Forgets the files of the modules that are no longer open.</summary>
    public void Keep(IReadOnlyList<ModuleSnapshot> modules)
    {
        if (_tests.Count == 0 && _modules.Count == 0)
        {
            return;
        }

        var open = modules.Select(snapshot => snapshot.Module.Key).ToHashSet();

        // Removing entries while enumerating a dictionary is safe since .NET Core 3.0.
        foreach (var test in _tests.Keys)
        {
            if (!open.Contains(test.Module))
            {
                _tests.Remove(test);
            }
        }

        foreach (var module in _modules.Keys)
        {
            if (!open.Contains(module))
            {
                _modules.Remove(module);
            }
        }
    }

    /// <summary>The files of a test, or of a module.</summary>
    public IReadOnlyList<Attachment> Get(TestNode node)
    {
        var files = node.Test is { } test ? _tests.GetValueOrDefault(test.Key)
            : node.ModuleKey is { } module ? _modules.GetValueOrDefault(module)
            : null;

        // A copy, so that a view sees the files that arrive later as a change.
        return files is null ? [] : [.. files];
    }

    private static List<Attachment> GetOrAdd<TKey>(Dictionary<TKey, List<Attachment>> files, TKey key)
        where TKey : notnull
    {
        if (!files.TryGetValue(key, out var list))
        {
            files[key] = list = [];
        }

        return list;
    }
}
