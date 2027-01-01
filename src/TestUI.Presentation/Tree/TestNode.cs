using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using TestUI.Contracts;

namespace TestUI.Presentation.Tree;

/// <summary>Level of a node in the test tree.</summary>
public enum TestNodeKind
{
    /// <summary>A test module.</summary>
    Module,

    /// <summary>A namespace.</summary>
    Namespace,

    /// <summary>A set of categories.</summary>
    Category,

    /// <summary>A test class.</summary>
    Class,

    /// <summary>A method with several data rows.</summary>
    Method,

    /// <summary>A single test.</summary>
    Test,
}

/// <summary>A row of the test tree: a test, or a group with the combined state of its tests.</summary>
public sealed class TestNode : ObservableObject
{
    private static readonly int _statusCount = Enum.GetValues<TestStatus>().Length;

    // By importance: a group shows the first of these that one of its tests has.
    private static readonly TestStatus[] _groupStatuses =
    [
        TestStatus.Failed,
        TestStatus.Aborted,
        TestStatus.Running,
        TestStatus.Pending,
        TestStatus.Inconclusive,
        TestStatus.Passed,
        TestStatus.Skipped,
    ];

    private readonly int[] _counts = new int[_statusCount];
    private readonly List<TestNode> _children = [];
    private bool _isExpanded;
    private string? _note;

    internal TestNode(TestNodeKind kind, string name, TestNode? parent, string path)
    {
        Kind = kind;
        Name = name;
        Parent = parent;
        Path = path;
        ModuleName = parent?.ModuleName ?? name;
        Depth = parent is null ? 0 : parent.Depth + 1;
    }

    /// <summary>Level of the node.</summary>
    public TestNodeKind Kind { get; }

    /// <summary>Text to display.</summary>
    public string Name { get; }

    /// <summary>Distance from the top of the tree, for indentation.</summary>
    public int Depth { get; }

    /// <summary>The test, when the node is one.</summary>
    public TestDescriptor? Test { get; internal set; }

    /// <summary>The module, when the node is one. The path of a module row is the value of its key.</summary>
    internal ModuleKey? ModuleKey => Kind is TestNodeKind.Module ? new ModuleKey(Path) : null;

    /// <summary>Status of the test, or the most important status of the group.</summary>
    public TestStatus Status { get; private set; }

    /// <summary>Duration of the test, or the sum of the group.</summary>
    public TimeSpan Duration { get; private set; }

    /// <summary>Duration to display, or an empty string.</summary>
    public string DurationText => Duration > TimeSpan.Zero ? DurationFormat.Format(Duration) : string.Empty;

    /// <summary>Number of tests in a group.</summary>
    public int TestCount { get; private set; }

    /// <summary>Number of tests to display, or an empty string for a test.</summary>
    public string CountText => HasChildren ? TestCount.ToString(CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>Whether the node can be expanded.</summary>
    public bool HasChildren => _children.Count > 0;

    /// <summary>Whether the children are shown. Change it with <see cref="TestTree.SetExpanded"/>.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        internal set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>Extra information, such as "Not built".</summary>
    public string? Note
    {
        get => _note;
        internal set => SetProperty(ref _note, value);
    }

    /// <summary>Whether the test has been running for so long that it may be stuck.</summary>
    public bool IsHanging { get; private set; }

    /// <summary>What a screen reader announces.</summary>
    public string AccessibleName => IsHanging ? $"{Name}, {StatusText.Get(Status)}, {Note}" : $"{Name}, {StatusText.Get(Status)}";

    /// <summary>Group that contains the node.</summary>
    public TestNode? Parent { get; }

    /// <summary>Nodes of a group, sorted by name.</summary>
    public IReadOnlyList<TestNode> Children => _children;

    /// <summary>Position in the tree that stays the same when tests are found again.</summary>
    internal string Path { get; }

    /// <summary>Whether the node, or a test below it, passes the filter.</summary>
    internal bool IsMatch { get; set; } = true;

    /// <summary>Whether the node is one of the visible rows.</summary>
    internal bool IsVisible => IsMatch && (Parent is null || (Parent.IsExpanded && Parent.IsVisible));

    /// <summary>When the test was first seen running, in the units of the time provider.</summary>
    internal long? RunningSince { get; set; }

    /// <summary>Name of the module that contains the node.</summary>
    internal string ModuleName { get; }

    /// <summary>Text that a search looks into.</summary>
    internal string SearchText { get; set; } = string.Empty;

    /// <summary>Number of tests below the node, or 1 for a test, that have a status.</summary>
    public int GetCount(TestStatus status)
    {
        return Kind is TestNodeKind.Test ? (Status == status ? 1 : 0) : _counts[(int)status];
    }

    /// <summary>Every test at or below the node.</summary>
    public IEnumerable<TestDescriptor> GetTests()
    {
        if (Test is not null)
        {
            return [Test];
        }

        return _children.SelectMany(child => child.GetTests());
    }

    /// <summary>The row of every test at or below the node, in the order of the tree.</summary>
    internal IEnumerable<TestNode> GetTestNodes()
    {
        return Kind is TestNodeKind.Test ? [this] : _children.SelectMany(child => child.GetTestNodes());
    }

    /// <summary>Returns the accessible name, which WinUI announces for a row.</summary>
    public override string ToString()
    {
        return AccessibleName;
    }

    internal void AddChild(TestNode child)
    {
        _children.Add(child);
    }

    internal void SortChildren(TestSorting sorting)
    {
        _children.Sort(sorting is TestSorting.Duration ? CompareDuration : CompareName);

        foreach (var child in _children)
        {
            child.SortChildren(sorting);
        }
    }

    internal static int CompareName(TestNode left, TestNode right)
    {
        var byName = StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name);
        return byName != 0 ? byName : string.CompareOrdinal(left.Path, right.Path);
    }

    internal static int CompareDuration(TestNode left, TestNode right)
    {
        var byDuration = right.Duration.CompareTo(left.Duration);
        return byDuration != 0 ? byDuration : CompareName(left, right);
    }

    /// <summary>Sets the state of a new test and adds it to its groups, without notification.</summary>
    internal void Initialize(TestStatus status, TimeSpan duration)
    {
        Status = status;
        Duration = duration;
        TestCount = 1;

        for (var group = Parent; group is not null; group = group.Parent)
        {
            group._counts[(int)status]++;
            group.TestCount++;
            group.Duration += duration;
            group.Status = group.GetGroupStatus();
        }
    }

    /// <summary>Changes the state of a test and of its groups. The caller notifies the changed groups once per batch.</summary>
    internal void Update(TestStatus status, TimeSpan duration, HashSet<TestNode> changedGroups)
    {
        if (Status == status && Duration == duration)
        {
            return;
        }

        for (var group = Parent; group is not null; group = group.Parent)
        {
            group._counts[(int)Status]--;
            group._counts[(int)status]++;
            group.Duration += duration - Duration;
            changedGroups.Add(group);
        }

        Status = status;
        Duration = duration;

        if (status != TestStatus.Running)
        {
            RunningSince = null;
            ClearHanging();
        }

        NotifyState();
    }

    internal void MarkHanging()
    {
        IsHanging = true;
        Note = Strings.TestHanging;
        NotifyState();
    }

    internal void RefreshGroup()
    {
        Status = GetGroupStatus();
        NotifyState();
    }

    private TestStatus GetGroupStatus()
    {
        foreach (var status in _groupStatuses)
        {
            if (_counts[(int)status] > 0)
            {
                return status;
            }
        }

        return TestStatus.NotRun;
    }

    private void ClearHanging()
    {
        if (IsHanging)
        {
            IsHanging = false;
            Note = null;
        }
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(AccessibleName));
    }
}
