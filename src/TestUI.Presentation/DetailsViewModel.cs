using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using TestUI.Contracts;
using TestUI.Presentation.Tree;

namespace TestUI.Presentation;

/// <summary>The right side of the window: everything about the selected row.</summary>
public sealed class DetailsViewModel : ObservableObject
{
    private TestNode? _node;
    private TestDetails? _details;

    /// <summary>Whether a row is selected.</summary>
    public bool IsVisible => _node is not null;

    /// <summary>Name of the row.</summary>
    public string Title => _node?.Name ?? string.Empty;

    /// <summary>Where the row is in the tree.</summary>
    public string Subtitle => _node?.Test is { } test
        ? string.Join('.', new[] { test.Namespace, test.ClassName }.Where(part => part.Length > 0))
        : string.Empty;

    /// <summary>Status of the row.</summary>
    public TestStatus Status => _node?.Status ?? TestStatus.NotRun;

    /// <summary>Status and duration, or the counters of a group.</summary>
    public string Summary => _node is null ? string.Empty : _node.Test is null ? GetGroupSummary(_node) : GetTestSummary(_node);

    /// <summary>Categories of the test.</summary>
    public string Categories => string.Join(", ", _node?.Test?.Categories ?? []);

    /// <summary>File and line of the test.</summary>
    public string Location => _node?.Test?.Location is { } location ? $"{Path.GetFileName(location.File)}:{location.Line}" : string.Empty;

    /// <summary>Failure message or skip reason.</summary>
    public string Message => _details?.Message?.Trim('\r', '\n') ?? string.Empty;

    /// <summary>Expected value.</summary>
    public string Expected => _details?.Expected ?? string.Empty;

    /// <summary>Actual value.</summary>
    public string Actual => _details?.Actual ?? string.Empty;

    /// <summary>Stack trace.</summary>
    public string StackTrace => _details?.StackTrace?.TrimEnd() ?? string.Empty;

    /// <summary>Standard output, followed by standard error.</summary>
    public string Output => string.Join(Environment.NewLine, new[] { _details?.StandardOutput, _details?.StandardError }.Where(text => !string.IsNullOrWhiteSpace(text))).Trim('\r', '\n');

    /// <summary>Whether <see cref="Categories"/> has a value.</summary>
    public bool HasCategories => Categories.Length > 0;

    /// <summary>Whether <see cref="Location"/> has a value.</summary>
    public bool HasLocation => Location.Length > 0;

    /// <summary>Whether <see cref="Message"/> has a value.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>Whether <see cref="Expected"/> or <see cref="Actual"/> has a value.</summary>
    public bool HasComparison => Expected.Length > 0 || Actual.Length > 0;

    /// <summary>Whether <see cref="StackTrace"/> has a value.</summary>
    public bool HasStackTrace => StackTrace.Length > 0;

    /// <summary>Whether <see cref="Output"/> has a value.</summary>
    public bool HasOutput => Output.Length > 0;

    internal void Show(TestNode? node)
    {
        if (_node?.Test?.Key != node?.Test?.Key || node?.Test is null)
        {
            _details = null;
        }

        _node = node;
        Refresh();
    }

    internal void SetDetails(TestDetails details)
    {
        if (_node?.Test?.Key == details.Test.Key)
        {
            _details = details;
            Refresh();
        }
    }

    /// <summary>Notifies that everything may have changed.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(string.Empty);
    }

    private static string GetTestSummary(TestNode node)
    {
        var status = StatusText.Get(node.Status);

        return node.DurationText.Length == 0 ? status : string.Format(CultureInfo.CurrentCulture, Strings.StatusWithDuration, status, node.DurationText);
    }

    private static string GetGroupSummary(TestNode node)
    {
        var counts = Enum.GetValues<TestStatus>()
            .Select(status => (Status: status, Count: node.GetCount(status)))
            .Where(pair => pair.Count > 0)
            .Select(pair => $"{pair.Count} {StatusText.Get(pair.Status).ToLower(CultureInfo.CurrentCulture)}");

        return node.HasChildren ? string.Join(", ", counts) : node.Note ?? string.Empty;
    }
}
