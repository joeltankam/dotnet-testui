using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace TestUI.Presentation.Tree;

/// <summary>The visible rows of the tree. Small changes are reported row by row, large ones as a reset.</summary>
public sealed class TestRowCollection : ObservableCollection<TestNode>
{
    internal const int MaxIndividualChanges = 200;

    /// <summary>Makes the collection equal to <paramref name="rows"/> with as few notifications as possible.</summary>
    internal void Synchronize(List<TestNode> rows)
    {
        var start = 0;
        var shortest = Math.Min(Count, rows.Count);

        while (start < shortest && ReferenceEquals(this[start], rows[start]))
        {
            start++;
        }

        var same = 0;

        while (same < shortest - start && ReferenceEquals(this[Count - 1 - same], rows[rows.Count - 1 - same]))
        {
            same++;
        }

        var removed = Count - start - same;
        var added = rows.Count - start - same;

        if (removed == 0 && added == 0)
        {
            return;
        }

        if (removed + added > MaxIndividualChanges)
        {
            Replace(rows);
            return;
        }

        for (var index = start + removed - 1; index >= start; index--)
        {
            RemoveAt(index);
        }

        for (var index = start; index < start + added; index++)
        {
            Insert(index, rows[index]);
        }
    }

    private void Replace(List<TestNode> rows)
    {
        Items.Clear();

        foreach (var row in rows)
        {
            Items.Add(row);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
