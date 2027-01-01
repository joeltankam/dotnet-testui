using TestUI.Contracts;

namespace TestUI.Presentation.Tree;

/// <summary>
/// The one tree of the window: every known test with its latest result. It exposes the visible rows as a flat list.
/// All members must be used from the user interface thread.
/// </summary>
public sealed class TestTree
{
    /// <summary>How long a test can run before it is reported as possibly hanging.</summary>
    public static readonly TimeSpan HangingAfter = TimeSpan.FromSeconds(60);

    private readonly TimeProvider _timeProvider;
    private readonly List<TestNode> _modules = [];
    private readonly Dictionary<ModuleKey, TestNode> _modulesByKey = [];
    private readonly Dictionary<TestKey, TestNode> _tests = [];
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
    private readonly HashSet<TestStatus> _statuses = [];
    private SearchQuery _query = SearchQuery.Empty;
    private TestGrouping _grouping;
    private TestSorting _sorting;

    /// <summary>Creates an empty tree.</summary>
    /// <param name="timeProvider">Clock that tells how long tests run. The system clock by default.</param>
    public TestTree(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>The visible rows.</summary>
    public TestRowCollection Rows { get; } = [];

    /// <summary>The top level of the tree.</summary>
    public IReadOnlyList<TestNode> Modules => _modules;

    /// <summary>Number of tests in the tree.</summary>
    public int TestCount => _tests.Count;

    internal bool IsFiltered => !_query.IsEmpty || _statuses.Count > 0;

    /// <summary>Number of tests that have a status.</summary>
    public int GetCount(TestStatus status)
    {
        return _modules.Sum(node => node.GetCount(status));
    }

    /// <summary>Finds the row of a test.</summary>
    public TestNode? Find(TestKey test)
    {
        return _tests.GetValueOrDefault(test);
    }

    /// <summary>Finds the row that took the place of a row after tests were found again.</summary>
    public TestNode? FindReplacement(TestNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Test is not null)
        {
            return Find(node.Test.Key);
        }

        return _modules.SelectMany(GetGroups).FirstOrDefault(group => group.Path == node.Path);
    }

    /// <summary>Finds the closest test with one of the statuses after or before a row, among the tests that pass the filter. The search continues at the other end.</summary>
    public TestNode? FindNext(TestNode? from, bool forward, params IReadOnlyList<TestStatus> statuses)
    {
        var tests = _modules.SelectMany(node => node.GetTestNodes()).Where(node => node.IsMatch).ToList();

        if (!forward)
        {
            tests.Reverse();
        }

        var start = from is null ? -1 : tests.IndexOf(from);

        if (start < 0 && from is not null)
        {
            // A group: the tests inside it come after the row, the others before.
            var inside = tests.FindIndex(node => IsBelow(node, from));
            start = inside < 0 ? -1 : forward ? inside - 1 : tests.FindLastIndex(node => IsBelow(node, from));
        }

        return tests.Skip(start + 1).Concat(tests.Take(start + 1)).FirstOrDefault(node => statuses.Contains(node.Status));

        static bool IsBelow(TestNode node, TestNode group)
        {
            for (var parent = node.Parent; parent is not null; parent = parent.Parent)
            {
                if (parent == group)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Expands the parents of a row.</summary>
    public void Reveal(TestNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            SetExpandedCore(parent, true);
        }

        UpdateRows();
    }

    /// <summary>Changes the levels and the order of the tree.</summary>
    public void SetLayout(TestGrouping grouping, TestSorting sorting)
    {
        var isRegrouped = _grouping != grouping;
        _grouping = grouping;
        _sorting = sorting;

        if (isRegrouped)
        {
            foreach (var (key, node) in _modulesByKey.ToList())
            {
                Replace(key, node, [.. node.GetTests()]);
            }

            ApplyFilter();
        }

        Sort();
    }

    /// <summary>Puts the rows in order again, after results changed their durations.</summary>
    public void Sort()
    {
        _modules.Sort(_sorting is TestSorting.Duration ? TestNode.CompareDuration : TestNode.CompareName);

        foreach (var node in _modules)
        {
            node.SortChildren(_sorting);
        }

        UpdateRows();
    }

    /// <summary>Adds and removes modules, and updates their state.</summary>
    public void SetModules(IReadOnlyList<ModuleSnapshot> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        var keys = modules.Select(snapshot => snapshot.Module.Key).ToHashSet();
        var isChanged = false;

        foreach (var key in _modulesByKey.Keys.Where(key => !keys.Contains(key)).ToList())
        {
            RemoveModule(key);
            isChanged = true;
        }

        var ambiguousNames = modules.CountBy(snapshot => snapshot.Module.Name).Where(pair => pair.Value > 1).Select(pair => pair.Key).ToHashSet();

        foreach (var snapshot in modules)
        {
            if (!_modulesByKey.TryGetValue(snapshot.Module.Key, out var node))
            {
                node = CreateModule(snapshot.Module, ambiguousNames.Contains(snapshot.Module.Name));
                AddModule(snapshot.Module.Key, node);
                isChanged = true;
            }

            node.Note = GetNote(snapshot);
        }

        if (isChanged)
        {
            ApplyFilter();
        }
    }

    /// <summary>Replaces the tests of a module and keeps the results of those that still exist.</summary>
    public void SetTests(ModuleKey moduleKey, IReadOnlyList<TestDescriptor> tests)
    {
        ArgumentNullException.ThrowIfNull(tests);

        if (!_modulesByKey.TryGetValue(moduleKey, out var old))
        {
            return;
        }

        Replace(moduleKey, old, tests);
        ApplyFilter();
    }

    /// <summary>Applies a batch of results.</summary>
    public void Apply(IReadOnlyList<TestUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(updates);

        var changedGroups = new HashSet<TestNode>();
        List<TestUpdate>? unknown = null;

        foreach (var update in updates)
        {
            if (_tests.TryGetValue(update.Test, out var node))
            {
                node.Update(update.Status, update.Duration ?? TimeSpan.Zero, changedGroups);
            }
            else if (update.Descriptor is not null)
            {
                (unknown ??= []).Add(update);
            }
        }

        foreach (var group in changedGroups)
        {
            group.RefreshGroup();
        }

        if (unknown is not null)
        {
            AddUnknownTests(unknown);
        }
        else if (_statuses.Count > 0 || _query.UsesStatus)
        {
            ApplyFilter();
        }
    }

    /// <summary>Replaces every result, for example to show another session. Tests without a result become not run.</summary>
    public void ReplaceResults(IReadOnlyCollection<TestUpdate> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var kept = results.Select(result => result.Test).ToHashSet();
        Apply([.. _tests.Keys.Where(test => !kept.Contains(test)).Select(test => new TestUpdate(test, TestStatus.NotRun, null, null)), .. results]);
    }

    /// <summary>Flags the tests that have been running for longer than <see cref="HangingAfter"/>. Returns whether any test was flagged.</summary>
    public bool FlagHangingTests()
    {
        if (GetCount(TestStatus.Running) == 0)
        {
            return false;
        }

        var now = _timeProvider.GetTimestamp();
        var isChanged = false;

        foreach (var node in _tests.Values)
        {
            if (node.Status != TestStatus.Running || node.IsHanging)
            {
                continue;
            }

            node.RunningSince ??= now;

            if (_timeProvider.GetElapsedTime(node.RunningSince.Value, now) >= HangingAfter)
            {
                node.MarkHanging();
                isChanged = true;
            }
        }

        return isChanged;
    }

    /// <summary>Shows only the tests that match a search and have one of the statuses. Empty criteria are ignored.</summary>
    public void SetFilter(string text, IReadOnlyCollection<TestStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(statuses);

        _query = SearchQuery.Parse(text);
        _statuses.Clear();
        _statuses.UnionWith(statuses);
        _collapsed.Clear();
        ApplyFilter();
    }

    /// <summary>Shows or hides the children of a row.</summary>
    public void SetExpanded(TestNode node, bool isExpanded)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (!node.HasChildren || node.IsExpanded == isExpanded)
        {
            return;
        }

        SetExpandedCore(node, isExpanded);
        UpdateRows();
    }

    /// <summary>Expands or collapses every row.</summary>
    public void SetAllExpanded(bool isExpanded)
    {
        foreach (var group in _modules.SelectMany(GetGroups))
        {
            SetExpandedCore(group, isExpanded);
        }

        UpdateRows();
    }

    private static string? GetNote(ModuleSnapshot snapshot)
    {
        return snapshot.State switch
        {
            ModuleState.NotBuilt => Strings.ModuleNotBuilt,
            ModuleState.Discovering => Strings.ModuleDiscovering,
            ModuleState.Failed => Strings.ModuleFailed,
            _ when snapshot.IsOutOfDate => Strings.ModuleOutOfDate,
            _ => null,
        };
    }

    private static TestNode CreateModule(TestModule testModule, bool isAmbiguous)
    {
        var name = isAmbiguous && testModule.TargetFramework is not null ? $"{testModule.Name} ({testModule.TargetFramework})" : testModule.Name;

        return new TestNode(TestNodeKind.Module, name, parent: null, testModule.Key.Value) { IsExpanded = true };
    }

    private static IEnumerable<TestNode> GetGroups(TestNode node)
    {
        return node.HasChildren ? node.Children.SelectMany(GetGroups).Prepend(node) : node.Kind is TestNodeKind.Test ? [] : [node];
    }

    private static void AddVisibleRows(TestNode node, List<TestNode> rows)
    {
        if (!node.IsMatch)
        {
            return;
        }

        rows.Add(node);

        if (!node.IsExpanded)
        {
            return;
        }

        foreach (var child in node.Children)
        {
            AddVisibleRows(child, rows);
        }
    }

    private void Replace(ModuleKey key, TestNode old, IReadOnlyList<TestDescriptor> tests)
    {
        var results = old.GetTestNodes().ToDictionary(node => node.Test!.Key);
        RemoveModule(key);
        var node = new TestNode(TestNodeKind.Module, old.Name, parent: null, old.Path) { Note = old.Note };
        AddTests(node, tests, results);
        AddModule(key, node);
    }

    private void AddModule(ModuleKey key, TestNode node)
    {
        _modulesByKey[key] = node;
        Comparison<TestNode> compare = _sorting is TestSorting.Duration ? TestNode.CompareDuration : TestNode.CompareName;
        var index = _modules.FindIndex(other => compare(other, node) > 0);
        _modules.Insert(index < 0 ? _modules.Count : index, node);
    }

    private void RemoveModule(ModuleKey key)
    {
        if (!_modulesByKey.Remove(key, out var node))
        {
            return;
        }

        _modules.Remove(node);

        foreach (var test in node.GetTests())
        {
            _tests.Remove(test.Key);
        }
    }

    private void AddTests(TestNode moduleNode, IReadOnlyList<TestDescriptor> tests, Dictionary<TestKey, TestNode> results)
    {
        var groups = new Dictionary<string, TestNode>(StringComparer.Ordinal);
        var rowCounts = tests.CountBy(GetMethodPath).ToDictionary();

        foreach (var test in tests)
        {
            if (_tests.ContainsKey(test.Key))
            {
                continue;
            }

            var parent = moduleNode;

            if (_grouping is TestGrouping.Category)
            {
                parent = GetGroup(TestNodeKind.Category, test.Categories.Count == 0 ? Strings.NoCategory : string.Join(", ", test.Categories.Order(StringComparer.CurrentCultureIgnoreCase)), parent);
            }

            if (_grouping is TestGrouping.Namespace && test.Namespace.Length > 0)
            {
                parent = GetGroup(TestNodeKind.Namespace, test.Namespace, parent);
            }

            if (test.ClassName.Length > 0)
            {
                parent = GetGroup(TestNodeKind.Class, test.ClassName, parent, $"{test.Namespace}.{test.ClassName}");
            }

            if (test.MethodName.Length > 0 && rowCounts[GetMethodPath(test)] > 1)
            {
                parent = GetGroup(TestNodeKind.Method, test.MethodName, parent);
            }

            var node = new TestNode(TestNodeKind.Test, test.DisplayName, parent, test.Key.Uid)
            {
                Test = test,
                SearchText = $"{test.Namespace}.{test.ClassName}.{test.DisplayName}",
            };
            parent.AddChild(node);
            _tests[test.Key] = node;

            var result = results.GetValueOrDefault(test.Key);
            node.Initialize(result?.Status ?? TestStatus.NotRun, result?.Duration ?? TimeSpan.Zero);
        }

        moduleNode.SortChildren(_sorting);

        TestNode GetGroup(TestNodeKind kind, string name, TestNode parent, string? identity = null)
        {
            var path = $"{parent.Path}/{identity ?? name}";

            if (!groups.TryGetValue(path, out var group))
            {
                groups[path] = group = new TestNode(kind, name, parent, path);
                parent.AddChild(group);
            }

            return group;
        }

        static (string Namespace, string ClassName, string MethodName) GetMethodPath(TestDescriptor test)
        {
            return (test.Namespace, test.ClassName, test.MethodName);
        }
    }

    private void AddUnknownTests(List<TestUpdate> unknown)
    {
        foreach (var added in unknown.GroupBy(update => update.Test.Module))
        {
            if (_modulesByKey.TryGetValue(added.Key, out var node))
            {
                SetTests(added.Key, [.. node.GetTests(), .. added.Select(update => update.Descriptor!)]);
            }
        }

        Apply([.. unknown.Where(update => _tests.ContainsKey(update.Test))]);
    }

    private bool GetDefaultExpansion(TestNode node)
    {
        if (IsFiltered)
        {
            return !_collapsed.Contains(node.Path);
        }

        return _expanded.Contains(node.Path) || (node.Kind is TestNodeKind.Module or TestNodeKind.Namespace or TestNodeKind.Category && !_collapsed.Contains(node.Path));
    }

    private void SetExpandedCore(TestNode node, bool isExpanded)
    {
        node.IsExpanded = isExpanded;

        if (isExpanded)
        {
            _collapsed.Remove(node.Path);
        }
        else
        {
            _collapsed.Add(node.Path);
        }

        // What is expanded only to show matches is forgotten with the filter.
        if (!IsFiltered)
        {
            if (isExpanded)
            {
                _expanded.Add(node.Path);
            }
            else
            {
                _expanded.Remove(node.Path);
            }
        }
    }

    private void ApplyFilter()
    {
        foreach (var node in _modules)
        {
            Match(node);
        }

        UpdateRows();
    }

    private bool Match(TestNode node)
    {
        if (node.Kind is TestNodeKind.Test)
        {
            node.IsMatch = (_statuses.Count == 0 || _statuses.Contains(node.Status))
                && _query.Matches(node);
            return node.IsMatch;
        }

        var isMatch = !IsFiltered && !node.HasChildren;

        foreach (var child in node.Children)
        {
            isMatch |= Match(child);
        }

        node.IsMatch = isMatch;
        node.IsExpanded = GetDefaultExpansion(node);

        return isMatch;
    }

    private void UpdateRows()
    {
        var rows = new List<TestNode>(Rows.Count);

        foreach (var node in _modules)
        {
            AddVisibleRows(node, rows);
        }

        Rows.Synchronize(rows);
    }
}
