using System.Diagnostics;

using TestUI.Contracts;
using TestUI.Presentation.Tree;

namespace TestUI.Presentation.Tests;

[TestFixture(TestOf = typeof(TestTree))]
internal sealed class TestTreeTests
{
    private static readonly ModuleKey _module = new("Tests");

    [Test]
    public void SetTests_ShouldGroupByNamespaceClassAndMethod()
    {
        var tree = CreateTree(Test("Circle", "Area", "Area(1)"), Test("Circle", "Area", "Area(2)"), Test("Circle", "Slow"));

        tree.SetAllExpanded(true);

        Assert.That(Describe(tree), Is.EqualTo(new[]
        {
            "0 Tests (3)",
            "1 Shapes (3)",
            "2 Circle (3)",
            "3 Area (2)",
            "4 Area(1)",
            "4 Area(2)",
            "3 Slow",
        }));
    }

    [Test]
    public void SetTests_ShouldCollapseClasses_ByDefault()
    {
        var tree = CreateTree(Test("Circle", "Slow"));

        Assert.That(Describe(tree), Is.EqualTo(new[] { "0 Tests (1)", "1 Shapes (1)", "2 Circle (1)" }));
    }

    [Test]
    public void SetTests_ShouldKeepResultsAndExpansion_WhenTestsAreFoundAgain()
    {
        var tree = CreateTree(Test("Circle", "Slow"));
        tree.SetAllExpanded(true);
        tree.Apply([Update("Slow", TestStatus.Failed, 10)]);

        tree.SetTests(_module, [Test("Circle", "New"), Test("Circle", "Slow")]);

        Assert.That(Describe(tree).Skip(2), Is.EqualTo(new[] { "2 Circle (2)", "3 New", "3 Slow" }));
        Assert.That(tree.Find(Key("Slow"))!.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(tree.Modules[0].Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(tree.GetCount(TestStatus.NotRun), Is.EqualTo(1));
    }

    [Test]
    public void Apply_ShouldUpdateEveryGroup_WhenTestsChange()
    {
        var tree = CreateTree(Test("Circle", "A"), Test("Circle", "B"), Test("Square", "C"));

        tree.Apply([Update("A", TestStatus.Passed, 10), Update("B", TestStatus.Failed, 20), Update("C", TestStatus.Passed, 5)]);
        tree.Apply([Update("B", TestStatus.Passed, 30)]);

        var root = tree.Modules[0];
        Assert.That(root.Status, Is.EqualTo(TestStatus.Passed));
        Assert.That(root.GetCount(TestStatus.Passed), Is.EqualTo(3));
        Assert.That(root.GetCount(TestStatus.Failed), Is.Zero);
        Assert.That(root.Duration, Is.EqualTo(TimeSpan.FromMilliseconds(45)));
    }

    [Test]
    public void Apply_ShouldNotifyAGroupOnce_WhenManyOfItsTestsChange()
    {
        var tree = CreateTree([.. Enumerable.Range(0, 100).Select(index => Test("Circle", $"T{index}"))]);
        var notifications = 0;
        tree.Modules[0].PropertyChanged += (_, change) => notifications += change.PropertyName == nameof(TestNode.Status) ? 1 : 0;

        tree.Apply([.. Enumerable.Range(0, 100).Select(index => Update($"T{index}", TestStatus.Passed, 1))]);

        Assert.That(notifications, Is.EqualTo(1));
    }

    [Test]
    public void Apply_ShouldAddTests_WhenTheyWereNotDiscovered()
    {
        var tree = CreateTree(Test("Circle", "A"));
        tree.SetAllExpanded(true);

        tree.Apply([Update("B", TestStatus.Failed, 1) with { Descriptor = Test("Circle", "B") }]);

        Assert.That(Describe(tree), Does.Contain("3 B"));
        Assert.That(tree.Modules[0].Status, Is.EqualTo(TestStatus.Failed));
    }

    [Test]
    public void SetFilter_ShouldShowMatchesWithTheirParents_AndRestoreTheTreeAfterwards()
    {
        var tree = CreateTree(Test("Circle", "Area"), Test("Square", "Side"));
        var before = Describe(tree);

        tree.SetFilter("circle.AREA", []);
        var filtered = Describe(tree);
        tree.SetFilter(string.Empty, []);

        Assert.That(filtered, Is.EqualTo(new[] { "0 Tests (2)", "1 Shapes (2)", "2 Circle (1)", "3 Area" }));
        Assert.That(Describe(tree), Is.EqualTo(before));
    }

    [TestCase("area", ExpectedResult = "Area(1) Area(2)")]
    [TestCase("circle area", ExpectedResult = "Area(1) Area(2)")]
    [TestCase("class:square", ExpectedResult = "Side")]
    [TestCase("is:failed", ExpectedResult = "Area(2)")]
    [TestCase("is:failed|passed", ExpectedResult = "Area(1) Area(2)")]
    [TestCase("-is:failed area", ExpectedResult = "Area(1)")]
    [TestCase("cat:slow", ExpectedResult = "Side")]
    [TestCase("proj:other", ExpectedResult = "")]
    [TestCase("-area", ExpectedResult = "Side")]
    [TestCase("\"circle.area(1)\"", ExpectedResult = "Area(1)")]
    [TestCase("is:", ExpectedResult = "Area(1) Area(2) Side")]
    [TestCase("a:b", ExpectedResult = "")]
    [TestCase("CA", ExpectedResult = "Area(1) Area(2)")]
    [TestCase("SqSi", ExpectedResult = "Side")]
    [TestCase("AC", ExpectedResult = "")]
    public string SetFilter_ShouldUnderstandTheSearchSyntax(string search)
    {
        var tree = CreateTree(Test("Circle", "Area", "Area(1)"), Test("Circle", "Area", "Area(2)"), Test("Square", "Side") with { Categories = ["Slow"] });
        tree.Apply([Update("Area(1)", TestStatus.Passed, 1), Update("Area(2)", TestStatus.Failed, 1)]);

        tree.SetFilter(search, []);
        tree.SetAllExpanded(true);

        return string.Join(' ', tree.Rows.Where(row => row.Kind is TestNodeKind.Test).Select(row => row.Name));
    }

    [TestCase("", ExpectedResult = "is: cat: class: ns: proj:")]
    [TestCase("area ", ExpectedResult = "is: cat: class: ns: proj:")]
    [TestCase("c", ExpectedResult = "cat: class:")]
    [TestCase("cate", ExpectedResult = "category:")]
    [TestCase("-p", ExpectedResult = "proj:")]
    [TestCase("circle", ExpectedResult = "")]
    [TestCase("a:b", ExpectedResult = "")]
    [TestCase("is:", ExpectedResult = "failed passed skipped running pending aborted inconclusive notrun")]
    [TestCase("is:fa", ExpectedResult = "failed")]
    [TestCase("is:failed", ExpectedResult = "")]
    [TestCase("is:failed|", ExpectedResult = "passed skipped running pending aborted inconclusive notrun")]
    [TestCase("class:", ExpectedResult = "Circle Square")]
    [TestCase("class:ir", ExpectedResult = "Circle")]
    [TestCase("area class:sq", ExpectedResult = "Square")]
    [TestCase("cat:", ExpectedResult = "Slow Very slow")]
    public string Suggest_ShouldCompleteTheLastWord(string text)
    {
        var tree = CreateTree(Test("Circle", "Area"), Test("Square", "Side") with { Categories = ["Slow", "Very slow"] });
        tree.Apply([Update("Area", TestStatus.Passed, 1)]);

        return string.Join(' ', SearchSuggester.Suggest(text, tree.Modules.SelectMany(node => node.GetTestNodes())).Select(suggestion => suggestion.Label));
    }

    [TestCase("area is:fa", ExpectedResult = "area is:failed ")]
    [TestCase("-cat:ve", ExpectedResult = "-cat:\"Very slow\" ")]
    [TestCase("cat:slow|ve", ExpectedResult = "cat:slow|\"Very slow\" ")]
    [TestCase("proj", ExpectedResult = "proj:")]
    public string Suggest_ShouldReplaceTheLastWord_WhenChosen(string text)
    {
        var tree = CreateTree(Test("Circle", "Area") with { Categories = ["Slow", "Very slow"] });

        return SearchSuggester.Suggest(text, tree.Modules.SelectMany(node => node.GetTestNodes()))[0].Text;
    }

    [Test]
    public void Suggest_ShouldOnlyOfferKeysThatTheFilterUnderstands()
    {
        var tree = CreateTree(Test("Circle", "Area") with { Categories = ["Slow"] });
        var tests = tree.Modules.SelectMany(node => node.GetTestNodes()).ToList();

        foreach (var suggestion in SearchSuggester.Suggest(string.Empty, tests).Concat(SearchSuggester.Suggest("category", tests)))
        {
            Assert.That(SearchQuery.Parse($"{suggestion.Text}x").IsEmpty, Is.False, suggestion.Text);
        }

        foreach (var key in SearchKeys.All)
        {
            foreach (var value in SearchSuggester.Suggest($"{key.Name}:", tests))
            {
                Assert.That(SearchQuery.Parse(value.Text).IsEmpty, Is.False, value.Text);
            }
        }

        Assert.That(SearchKeys.All.Select(key => key.Name), Is.Unique.IgnoreCase);
    }

    [Test]
    public void SetLayout_ShouldGroupByCategory_AndKeepTheResults()
    {
        var tree = CreateTree(Test("Circle", "A") with { Categories = ["Slow", "Fast"] }, Test("Circle", "B"));
        tree.Apply([Update("A", TestStatus.Failed, 1)]);

        tree.SetLayout(TestGrouping.Category, TestSorting.Name);

        Assert.That(Describe(tree), Is.EqualTo(new[] { "0 Tests (2)", "1 Fast, Slow (1)", "2 Circle (1)", $"1 {Strings.NoCategory} (1)", "2 Circle (1)" }));
        Assert.That(tree.Find(Key("A"))!.Status, Is.EqualTo(TestStatus.Failed));
    }

    [Test]
    public void SetLayout_ShouldKeepClassesOfDifferentNamespacesApart()
    {
        var tree = CreateTree(Test("Circle", "A"), Test("Circle", "B") with { Namespace = "Solids" });

        tree.SetLayout(TestGrouping.Class, TestSorting.Name);

        Assert.That(Describe(tree), Is.EqualTo(new[] { "0 Tests (2)", "1 Circle (1)", "1 Circle (1)" }));
    }

    [Test]
    public void Sort_ShouldPutTheSlowestFirst()
    {
        var tree = CreateTree(Test("Circle", "A"), Test("Circle", "B"), Test("Square", "C"));
        tree.SetLayout(TestGrouping.Namespace, TestSorting.Duration);
        tree.SetAllExpanded(true);
        tree.Apply([Update("A", TestStatus.Passed, 1), Update("B", TestStatus.Passed, 5), Update("C", TestStatus.Passed, 9)]);

        tree.Sort();

        Assert.That(Describe(tree).Skip(2), Is.EqualTo(new[] { "2 Square (1)", "3 C", "2 Circle (2)", "3 B", "3 A" }));
    }

    [Test]
    public void FindNext_ShouldStartAfterTheRow_WhenItIsAGroup()
    {
        var tree = CreateTree(Test("Circle", "A"), Test("Oval", "B"), Test("Square", "C"));
        tree.Apply([Update("A", TestStatus.Failed, 1), Update("C", TestStatus.Failed, 1)]);
        var oval = tree.Find(Key("B"))!.Parent;

        Assert.That(tree.FindNext(oval, forward: true, TestStatus.Failed)!.Name, Is.EqualTo("C"));
        Assert.That(tree.FindNext(oval, forward: false, TestStatus.Failed)!.Name, Is.EqualTo("A"));
        Assert.That(tree.FindNext(oval, forward: true, TestStatus.Aborted), Is.Null);
    }

    [Test]
    public void SetFilter_ShouldFollowResults_WhenItUsesAStatus()
    {
        var tree = CreateTree(Test("Circle", "A"), Test("Circle", "B"));
        tree.SetFilter(string.Empty, [TestStatus.Failed]);

        tree.Apply([Update("B", TestStatus.Failed, 1)]);
        var failed = Describe(tree);
        tree.Apply([Update("B", TestStatus.Passed, 1)]);

        Assert.That(failed.Last(), Is.EqualTo("3 B"));
        Assert.That(tree.Rows, Is.Empty);
    }

    [Test]
    public void SetModules_ShouldShowModulesWithoutTests()
    {
        var tree = new TestTree();

        tree.SetModules([Snapshot("Tests", ModuleState.NotBuilt)]);

        Assert.That(tree.Rows.Single().Note, Is.EqualTo(Strings.ModuleNotBuilt));
    }

    [Test]
    public void SetModules_ShouldNoteTheModule_WhenItsSourcesChangedAfterTheBuild()
    {
        var tree = new TestTree();

        tree.SetModules([Snapshot("Tests", ModuleState.Ready) with { IsOutOfDate = true }]);

        Assert.That(tree.Rows.Single().Note, Is.EqualTo(Strings.ModuleOutOfDate));
    }

    [Test]
    public void SetModules_ShouldShowTheFramework_WhenAProjectHasSeveral()
    {
        var tree = new TestTree();

        tree.SetModules(
        [
            new ModuleSnapshot(new TestModule(new ModuleKey("1"), "Tests", TestPlatform.TestingPlatform, "a", null, "net10.0"), ModuleState.Ready, null),
            new ModuleSnapshot(new TestModule(new ModuleKey("2"), "Tests", TestPlatform.TestingPlatform, "b", null, "net8.0"), ModuleState.Ready, null),
        ]);

        Assert.That(tree.Rows.Select(row => row.Name), Is.EqualTo(new[] { "Tests (net10.0)", "Tests (net8.0)" }));
    }

    [Test]
    public void FlagHangingTests_ShouldFlagTheTestsThatRunForTooLong_UntilTheyFinish()
    {
        var clock = new ManualTimeProvider();
        var tree = new TestTree(clock);
        tree.SetModules([Snapshot("Tests", ModuleState.Ready)]);
        tree.SetTests(_module, [Test("Circle", "Slow"), Test("Circle", "Fast")]);
        tree.Apply([Update("Slow", TestStatus.Running, 0), Update("Fast", TestStatus.Running, 0)]);
        var slow = tree.Find(Key("Slow"))!;

        tree.FlagHangingTests();
        clock.Advance(TestTree.HangingAfter - TimeSpan.FromSeconds(1));
        var early = tree.FlagHangingTests();
        tree.Apply([Update("Fast", TestStatus.Passed, 10)]);
        clock.Advance(TimeSpan.FromSeconds(1));
        var late = tree.FlagHangingTests();

        Assert.That(early, Is.False);
        Assert.That(late, Is.True);
        Assert.That(slow.IsHanging, Is.True);
        Assert.That(slow.Note, Is.EqualTo(Strings.TestHanging));
        Assert.That(tree.Find(Key("Fast"))!.IsHanging, Is.False);

        tree.Apply([Update("Slow", TestStatus.Failed, 70_000)]);

        Assert.That(slow.IsHanging, Is.False);
        Assert.That(slow.Note, Is.Null);
        Assert.That(tree.FlagHangingTests(), Is.False);
    }

    [Test]
    public void Tree_ShouldStayFast_With50000Tests()
    {
        // The limits are three times the budgets of the specification, to accept slow machines.
        var tests = Enumerable.Range(0, 50_000).Select(index => Test($"Class{index / 50}", $"Method{index}")).ToList();
        var tree = new TestTree();
        tree.SetModules([Snapshot("Tests", ModuleState.Ready)]);

        var building = Measure(() => tree.SetTests(_module, tests));
        var expanding = Measure(() => tree.SetAllExpanded(true));
        var filtering = Measure(() => tree.SetFilter("method4999", []));
        tree.SetFilter(string.Empty, []);
        var updates = tests.Take(2000).Select(test => new TestUpdate(test.Key, TestStatus.Passed, TimeSpan.FromMilliseconds(1), null)).ToList();
        var updating = Measure(() => tree.Apply(updates));

        TestContext.Out.WriteLine($"build {building} ms, expand {expanding} ms, filter {filtering} ms, 2000 updates {updating} ms");
        Assert.That(tree.Rows, Has.Count.EqualTo(51_002));
        Assert.That(building, Is.LessThan(1500));
        Assert.That(filtering, Is.LessThan(300));
        Assert.That(updating, Is.LessThan(150));
    }

    private static long Measure(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();

        return watch.ElapsedMilliseconds;
    }

    private static TestTree CreateTree(params TestDescriptor[] tests)
    {
        var tree = new TestTree();
        tree.SetModules([Snapshot("Tests", ModuleState.Ready)]);
        tree.SetTests(_module, tests);

        return tree;
    }

    private static ModuleSnapshot Snapshot(string name, ModuleState state)
    {
        return new ModuleSnapshot(new TestModule(new ModuleKey(name), name, TestPlatform.TestingPlatform, $"{name}.dll", null, "net10.0"), state, null);
    }

    private static TestKey Key(string uid)
    {
        return new TestKey(_module, uid);
    }

    private static TestDescriptor Test(string className, string method, string? displayName = null)
    {
        return new TestDescriptor(Key(displayName ?? method), displayName ?? method) { Namespace = "Shapes", ClassName = className, MethodName = method };
    }

    private static TestUpdate Update(string uid, TestStatus status, int milliseconds)
    {
        return new TestUpdate(Key(uid), status, TimeSpan.FromMilliseconds(milliseconds), Descriptor: null);
    }

    private static List<string> Describe(TestTree tree)
    {
        return [.. tree.Rows.Select(row => row.HasChildren ? $"{row.Depth} {row.Name} ({row.TestCount})" : $"{row.Depth} {row.Name}")];
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp = 1;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp()
        {
            return _timestamp;
        }

        public void Advance(TimeSpan time)
        {
            _timestamp += (long)time.TotalMilliseconds;
        }
    }
}
