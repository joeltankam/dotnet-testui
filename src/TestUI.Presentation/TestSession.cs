using CommunityToolkit.Mvvm.ComponentModel;

using TestUI.Contracts;

namespace TestUI.Presentation;

/// <summary>
/// A set of results and runs. Every session shows the same tree; each one keeps its own results and can run while the
/// others run. All members must be used from the user interface thread.
/// </summary>
public sealed class TestSession : ObservableObject
{
    private readonly Dictionary<TestKey, TestUpdate> _results = [];
    private string _name;

    internal TestSession(string name, Func<string, Task> openFile)
    {
        _name = name;
        Attachments = new AttachmentStore(openFile);
    }

    /// <summary>Name to display, which the user can change.</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, string.IsNullOrWhiteSpace(value) ? _name : value.Trim());
    }

    /// <summary>Whether the tab is editing its name.</summary>
    public bool IsRenaming
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The uncommitted name, separate from the displayed name.</summary>
    public string RenameText
    {
        get;
        set => SetProperty(ref field, value);
    } = string.Empty;

    /// <summary>Starts editing without changing the displayed name.</summary>
    public void BeginRename()
    {
        RenameText = Name;
        IsRenaming = true;
    }

    /// <summary>Accepts a nonblank name and ends editing.</summary>
    public void CommitRename()
    {
        Name = RenameText;
        IsRenaming = false;
    }

    /// <summary>Ends editing without changing the name.</summary>
    public void CancelRename()
    {
        IsRenaming = false;
    }

    /// <summary>Whether a run of the session is in progress.</summary>
    public bool IsRunning
    {
        get;
        internal set => SetProperty(ref field, value);
    }

    /// <summary>How the session builds and runs its tests.</summary>
    public SessionOptions Options { get; internal set; } = SessionOptions.Default;

    /// <summary>Whether the session shows the results of a file, which cannot run.</summary>
    public bool IsReadOnly { get; internal init; }

    internal SessionId Id { get; } = SessionId.New();

    /// <summary>Whether its results come from a file, even before they arrive.</summary>
    internal bool IsImported { get; init; }

    /// <summary>The last result of each test that the session ran.</summary>
    internal IReadOnlyCollection<TestUpdate> Results => _results.Values;

    internal AttachmentStore Attachments { get; }

    /// <summary>Whether a graceful stop has been requested, so the next stop forces termination.</summary>
    public bool IsStopping
    {
        get;
        internal set => SetProperty(ref field, value);
    }

    internal bool HasRun { get; set; }

    internal int Iteration { get; set; }

    /// <summary>The largest number of waiting tests seen in the run, which is its size.</summary>
    internal int RunTotal { get; set; }

    internal long RunStartedAt { get; set; }

    internal TimeSpan Elapsed { get; set; }

    internal string Backend { get; set; } = string.Empty;

    /// <summary>
    /// Keeps the last state of each test. A test that the tree does not know keeps its first description, and a test
    /// that runs again loses the files of its previous run.
    /// </summary>
    internal void Record(IReadOnlyList<TestUpdate> updates)
    {
        Attachments.ForgetTests(updates.Where(update => update.Status is TestStatus.Pending).Select(update => update.Test));

        foreach (var update in updates)
        {
            _results[update.Test] = update.Descriptor is null && _results.TryGetValue(update.Test, out var previous)
                ? update with { Descriptor = previous.Descriptor }
                : update;
        }
    }

    /// <summary>Forgets the results of tests, which no longer belong to the session.</summary>
    internal void Remove(IReadOnlyCollection<TestKey> tests)
    {
        foreach (var test in tests)
        {
            _results.Remove(test);
        }

        Attachments.ForgetTests(tests);
    }

    /// <summary>Forgets every result, when the sources are closed.</summary>
    internal void Clear()
    {
        Attachments.ForgetTests(_results.Keys.ToList());
        _results.Clear();
        HasRun = false;
        Backend = string.Empty;
    }
}
