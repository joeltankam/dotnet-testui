using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using TestUI.Contracts;
using TestUI.Presentation.Tree;

namespace TestUI.Presentation;

/// <summary>A line of source code.</summary>
/// <param name="Number">Line number in the file.</param>
/// <param name="Text">The code.</param>
/// <param name="IsHighlighted">Whether it is the line of interest.</param>
public sealed record CodeLine(int Number, string Text, bool IsHighlighted);

/// <summary>A line of a stack trace.</summary>
/// <param name="Text">The line, without its file.</param>
/// <param name="File">File name and line number, or an empty string.</param>
/// <param name="FilePath">Full path and line number, or an empty string.</param>
/// <param name="Open">Opens the file in the editor.</param>
public sealed record StackFrame(string Text, string File, string FilePath, IRelayCommand Open)
{
    /// <summary>Whether the frame can be opened.</summary>
    public bool HasFile => File.Length > 0;
}

/// <summary>A group above the selected row, in the breadcrumb.</summary>
/// <param name="Node">The row of the group.</param>
/// <param name="HasSeparator">Whether a separator goes before it.</param>
public sealed record Crumb(TestNode Node, bool HasSeparator)
{
    /// <summary>Name of the group.</summary>
    public string Name => Node.Name;
}

/// <summary>The right side of the window: everything about the selected row.</summary>
public sealed class DetailsViewModel : ObservableObject
{
    private const int MaxListedTests = 5;

    private readonly Func<SourceLocation, Task> _open;
    private readonly Action<TestNode> _select;
    private readonly Func<TestNode, IReadOnlyList<Attachment>> _attachments;
    private TestNode? _node;
    private TestDetailsLoaded? _result;
    private IReadOnlyList<StackFrame> _allFrames = [];
    private bool _showAllFrames;

    internal DetailsViewModel(Func<SourceLocation, Task> open, Action<TestNode> select, Func<TestNode, IReadOnlyList<Attachment>> attachments)
    {
        _open = open;
        _select = select;
        _attachments = attachments;
        SelectTest = new RelayCommand<TestNode>(node => _select(node!));
        ToggleFrames = new RelayCommand(() =>
        {
            _showAllFrames = !_showAllFrames;
            ShowFrames();
            OnPropertyChanged(string.Empty);
        });
    }

    /// <summary>Whether a row is selected.</summary>
    public bool IsVisible => _node is not null;

    /// <summary>Whether the row is a test, not a group.</summary>
    public bool IsTest => _node?.Test is not null;

    /// <summary>Name of the row.</summary>
    public string Title => _node?.Name ?? string.Empty;

    /// <summary>The groups above the row, from the top of the tree. Each one selects its row.</summary>
    public IReadOnlyList<Crumb> Breadcrumb { get; private set; } = [];

    /// <summary>What the row is, such as a class.</summary>
    public string Kind => _node is null ? string.Empty : KindText.Get(_node.Kind).ToUpper(CultureInfo.CurrentCulture);

    /// <summary>Namespace, class and name of a test.</summary>
    public string FullName => IsTest ? GetFullName() : string.Empty;

    /// <summary>Status of the row.</summary>
    public TestStatus Status => _node?.Status ?? TestStatus.NotRun;

    /// <summary>Status and duration, or the counters of a group.</summary>
    public string Summary => _node is null ? string.Empty : _node.Test is null ? GetGroupSummary(_node) : GetTestSummary(_node);

    /// <summary>Categories of the test.</summary>
    public IReadOnlyList<string> Categories => _node?.Test?.Categories ?? [];

    /// <summary>File and line of the test.</summary>
    public string Location => FormatLocation(SourceLocation);

    /// <summary>Failure message or skip reason.</summary>
    public string Message => _result?.Details.Message?.Trim('\r', '\n') ?? string.Empty;

    /// <summary>Whether the message describes a failure.</summary>
    public bool IsFailure => Status is TestStatus.Failed or TestStatus.Aborted;

    /// <summary>Comparison of the expected and actual values.</summary>
    public IReadOnlyList<DiffLine> Comparison { get; private set; } = [];

    /// <summary>Stack trace, with links to the source files. Frames of libraries, which have no source file, are hidden until asked for.</summary>
    public IReadOnlyList<StackFrame> StackTrace { get; private set; } = [];

    /// <summary>Whether frames are hidden, or could be.</summary>
    public bool CanToggleFrames { get; private set; }

    /// <summary>Text of <see cref="ToggleFrames"/>.</summary>
    public string ToggleFramesText => _showAllFrames
        ? Strings.StackOnlyMyCode
        : string.Format(CultureInfo.CurrentCulture, Strings.StackShowHidden, _allFrames.Count - StackTrace.Count);

    /// <summary>Shows or hides the frames that have no source file.</summary>
    public IRelayCommand ToggleFrames { get; }

    /// <summary>File and line of <see cref="Source"/>.</summary>
    public string SourceTitle => FormatLocation(_result?.Source?.Location);

    /// <summary>Code around the failure.</summary>
    public IReadOnlyList<CodeLine> Source { get; private set; } = [];

    /// <summary>Standard output, followed by standard error.</summary>
    public string Output => string.Join(Environment.NewLine, new[] { _result?.Details.StandardOutput, _result?.Details.StandardError }.Where(text => !string.IsNullOrWhiteSpace(text))).Trim('\r', '\n');

    /// <summary>First failed tests of a group.</summary>
    public ObservableCollection<TestNode> FailedTests { get; } = [];

    /// <summary>Slowest tests of a group.</summary>
    public ObservableCollection<TestNode> SlowestTests { get; } = [];

    /// <summary>Files that the last run of the test produced, or that its module produced for no test.</summary>
    public IReadOnlyList<Attachment> Attachments { get; private set; } = [];

    /// <summary>Selects a test of <see cref="FailedTests"/> or <see cref="SlowestTests"/>. The parameter is its row.</summary>
    public IRelayCommand SelectTest { get; }

    /// <summary>Whether <see cref="Breadcrumb"/> has a value.</summary>
    public bool HasBreadcrumb => Breadcrumb.Count > 0;

    /// <summary>Whether <see cref="FullName"/> has a value.</summary>
    public bool HasFullName => IsTest;

    /// <summary>Whether <see cref="Location"/> has a value.</summary>
    public bool HasLocation => Location.Length > 0;

    /// <summary>Whether <see cref="Message"/> has a value.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>Whether <see cref="Comparison"/> has a value.</summary>
    public bool HasComparison => Comparison.Count > 0;

    /// <summary>Whether <see cref="StackTrace"/> has a value.</summary>
    public bool HasStackTrace => StackTrace.Count > 0;

    /// <summary>Whether <see cref="Source"/> has a value.</summary>
    public bool HasSource => Source.Count > 0;

    /// <summary>Whether <see cref="Output"/> has a value.</summary>
    public bool HasOutput => Output.Length > 0;

    /// <summary>Whether <see cref="FailedTests"/> has a value.</summary>
    public bool HasFailedTests => FailedTests.Count > 0;

    /// <summary>Whether <see cref="SlowestTests"/> has a value.</summary>
    public bool HasSlowestTests => SlowestTests.Count > 0;

    /// <summary>Whether <see cref="Attachments"/> has a value.</summary>
    public bool HasAttachments => Attachments.Count > 0;

    /// <summary>What to open for the row: the line that failed, or the test.</summary>
    internal SourceLocation? SourceLocation => _result?.Source?.Location ?? _node?.Test?.Location;

    internal void Show(TestNode? node)
    {
        if (_node?.Test?.Key != node?.Test?.Key || node?.Test is null)
        {
            SetResult(null);
        }

        _node = node;
        Breadcrumb = [.. GetParents().Reverse().Select((parent, index) => new Crumb(parent, index > 0))];
        Refresh();
    }

    internal void SetDetails(TestDetailsLoaded result)
    {
        if (_node?.Test?.Key == result.Details.Test.Key)
        {
            SetResult(result);
            OnPropertyChanged(string.Empty);
        }
    }

    /// <summary>Notifies that everything may have changed.</summary>
    internal void Refresh()
    {
        var tests = _node is { Test: null } group ? group.GetTestNodes().ToList() : [];
        Replace(FailedTests, tests.Where(node => node.Status is TestStatus.Failed or TestStatus.Aborted).Take(MaxListedTests));
        Replace(SlowestTests, tests.Where(node => node.Duration > TimeSpan.Zero).OrderByDescending(node => node.Duration).Take(MaxListedTests));
        Attachments = _node is null ? [] : _attachments(_node);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>The result as text, for the clipboard.</summary>
    internal string GetText()
    {
        var parts = new[] { _node?.Test is null ? Title : GetFullName(), Summary, Message, _result?.Details.StackTrace?.TrimEnd(), Output };

        return string.Join(Environment.NewLine + Environment.NewLine, parts.Where(part => !string.IsNullOrEmpty(part)));
    }

    internal string GetFullName()
    {
        return _node is null ? string.Empty : GetFullName(_node);
    }

    internal static string GetFullName(TestNode node)
    {
        return node.Test is { } test
            ? string.Join('.', new[] { test.Namespace, test.ClassName, test.DisplayName }.Where(part => part.Length > 0))
            : node.Name;
    }

    private static void Replace(ObservableCollection<TestNode> list, IEnumerable<TestNode> nodes)
    {
        var items = nodes.ToList();

        // Rows that did not change keep their controls.
        if (!list.SequenceEqual(items))
        {
            list.Clear();
            items.ForEach(list.Add);
        }
    }

    private static string FormatLocation(SourceLocation? location)
    {
        return location is null ? string.Empty : $"{Path.GetFileName(location.File)}:{location.Line}";
    }

    private static string FormatPath(SourceLocation location)
    {
        return string.Create(CultureInfo.CurrentCulture, $"{location.File}:{location.Line}");
    }

    private static string GetTestSummary(TestNode node)
    {
        var status = StatusText.Get(node.Status);

        if (node.IsHanging)
        {
            return $"{status} · {node.Note}";
        }

        return node.DurationText.Length == 0 ? status : string.Format(CultureInfo.CurrentCulture, Strings.StatusWithDuration, status, node.DurationText);
    }

    private static string GetGroupSummary(TestNode node)
    {
        return node.HasChildren ? StatusText.Summarize(node.GetCount) : node.Note ?? string.Empty;
    }

    private IEnumerable<TestNode> GetParents()
    {
        for (var parent = _node?.Parent; parent is not null; parent = parent.Parent)
        {
            yield return parent;
        }
    }

    private void SetResult(TestDetailsLoaded? result)
    {
        _result = result;
        var details = result?.Details;
        Comparison = details?.Expected is null && details?.Actual is null ? [] : TextDiff.Compare(details.Expected ?? string.Empty, details.Actual ?? string.Empty);
        _allFrames = [.. result?.StackTrace.Select(CreateFrame) ?? []];
        ShowFrames();
        Source = result?.Source is { } source
            ? [.. source.Lines.Select((line, index) => new CodeLine(source.FirstLine + index, line, source.FirstLine + index == source.Location.Line))]
            : [];
    }

    private void ShowFrames()
    {
        var mine = _allFrames.Where(frame => frame.HasFile).ToList();

        // A trace without any source file has nothing to narrow down to.
        CanToggleFrames = mine.Count > 0 && mine.Count < _allFrames.Count;
        StackTrace = _showAllFrames || !CanToggleFrames ? _allFrames : mine;
    }

    private StackFrame CreateFrame(StackTraceLine line)
    {
        if (line.Location is not { } location)
        {
            return new StackFrame(line.Text, string.Empty, string.Empty, new RelayCommand(static () => { }, static () => false));
        }

        // The file comes last, after a word such as "in".
        var text = line.Text[..line.Text.LastIndexOf(location.File, StringComparison.Ordinal)].TrimEnd();
        var word = text.LastIndexOf(' ');

        return new StackFrame(word < 0 ? text : text[..word], FormatLocation(location), FormatPath(location), new AsyncRelayCommand(() => _open(location)));
    }
}
