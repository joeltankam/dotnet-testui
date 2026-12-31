using TestUI.Contracts;

namespace TestUI.Presentation.Tree;

/// <summary>
/// The one tree of the window: every known test with its latest result. It exposes the visible rows as a flat list.
/// All members must be used from the user interface thread.
/// </summary>
public sealed class TestTree
{
    private readonly List<TestNode> _modules = [];
    private readonly Dictionary<ModuleKey, TestNode> _modulesByKey = [];
    private readonly Dictionary<TestKey, TestNode> _tests = [];
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
    private readonly HashSet<TestStatus> _statuses = [];
    private string _text = string.Empty;

    /// <summary>The visible rows.</summary>
    public TestRowCollection Rows { get; } = [];

    /// <summary>The top level of the tree.</summary>
    public IReadOnlyList<TestNode> Modules => _modules;

    /// <summary>Number of tests in the tree.</summary>
    public int TestCount => _tests.Count;

    private bool IsFiltered => _text.Length > 0 || _statuses.Count > 0;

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

        var results = old.GetTests().ToDictionary(test => test.Key, test => _tests[test.Key]);
        RemoveModule(moduleKey);
        var node = new TestNode(TestNodeKind.Module, old.Name, parent: null, old.Path) { Note = old.Note };
        AddTests(node, tests, results);
        AddModule(moduleKey, node);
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
        else if (_statuses.Count > 0)
        {
            ApplyFilter();
        }
    }

    /// <summary>Shows only the tests that contain a text and have one of the statuses. Empty criteria are ignored.</summary>
    public void SetFilter(string text, IReadOnlyCollection<TestStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(statuses);

        _text = text.Trim();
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

    private void AddModule(ModuleKey key, TestNode node)
    {
        _modulesByKey[key] = node;
        var index = _modules.FindIndex(other => StringComparer.CurrentCultureIgnoreCase.Compare(other.Name, node.Name) > 0);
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

            if (test.Namespace.Length > 0)
            {
                parent = GetGroup(TestNodeKind.Namespace, test.Namespace, parent);
            }

            if (test.ClassName.Length > 0)
            {
                parent = GetGroup(TestNodeKind.Class, test.ClassName, parent);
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

        moduleNode.SortChildren();

        TestNode GetGroup(TestNodeKind kind, string name, TestNode parent)
        {
            var path = $"{parent.Path}/{name}";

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

        return _expanded.Contains(node.Path) || (node.Kind is TestNodeKind.Module or TestNodeKind.Namespace && !_collapsed.Contains(node.Path));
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
                && (_text.Length == 0 || node.SearchText.Contains(_text, StringComparison.OrdinalIgnoreCase));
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
