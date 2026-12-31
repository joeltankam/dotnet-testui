using System.Collections.Specialized;

using TestUI.Presentation.Tree;

namespace TestUI.Presentation.Tests;

[TestFixture(TestOf = typeof(TestRowCollection))]
internal sealed class TestRowCollectionTests
{
    [Test]
    public void Synchronize_ShouldReportOnlyWhatChanged_WhenRowsAreInserted()
    {
        var nodes = CreateNodes(6);
        var rows = new TestRowCollection();
        rows.Synchronize([nodes[0], nodes[1], nodes[5]]);
        var changes = Record(rows);

        rows.Synchronize(nodes);

        Assert.That(rows, Is.EqualTo(nodes));
        Assert.That(changes.Select(change => (change.Action, change.NewStartingIndex)), Is.EqualTo(new[]
        {
            (NotifyCollectionChangedAction.Add, 2),
            (NotifyCollectionChangedAction.Add, 3),
            (NotifyCollectionChangedAction.Add, 4),
        }));
    }

    [Test]
    public void Synchronize_ShouldReset_WhenThereAreManyChanges()
    {
        var nodes = CreateNodes(TestRowCollection.MaxIndividualChanges + 1);
        var rows = new TestRowCollection();
        var changes = Record(rows);

        rows.Synchronize(nodes);

        Assert.That(rows, Is.EqualTo(nodes));
        Assert.That(changes.Single().Action, Is.EqualTo(NotifyCollectionChangedAction.Reset));
    }

    [Test]
    public void Synchronize_ShouldBeSilent_WhenNothingChanged()
    {
        var nodes = CreateNodes(3);
        var rows = new TestRowCollection();
        rows.Synchronize(nodes);
        var changes = Record(rows);

        rows.Synchronize([.. nodes]);

        Assert.That(changes, Is.Empty);
    }

    private static List<TestNode> CreateNodes(int count)
    {
        return [.. Enumerable.Range(0, count).Select(index => new TestNode(TestNodeKind.Test, $"{index}", parent: null, $"{index}"))];
    }

    private static List<NotifyCollectionChangedEventArgs> Record(TestRowCollection rows)
    {
        var changes = new List<NotifyCollectionChangedEventArgs>();
        rows.CollectionChanged += (_, change) => changes.Add(change);

        return changes;
    }
}
