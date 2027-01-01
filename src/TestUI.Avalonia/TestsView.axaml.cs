using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

using TestUI.Presentation;
using TestUI.Presentation.Tree;

namespace TestUI.Desktop;

/// <summary>The test tree with its search box and counters.</summary>
internal sealed partial class TestsView : UserControl
{
    private string? _completedText;

    public TestsView()
    {
        InitializeComponent();
        TestList.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        SuggestionList.AddHandler(PointerPressedEvent, OnSuggestionPressed, RoutingStrategies.Tunnel);
        SearchBox.TextChanged += OnSearchTextChanged;
        SearchBox.GotFocus += OnSearchGotFocus;
        SearchBox.LostFocus += OnSearchLostFocus;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private bool AreSuggestionsOpen => SuggestionPopup.IsOpen;

    /// <summary>Moves the keyboard focus to the search box.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Lists the completions of the last word of the search box, and hides the list when there are none.</summary>
    private void ShowSuggestions()
    {
        var suggestions = ViewModel?.GetSearchSuggestions(SearchBox.Text ?? string.Empty) ?? [];

        SuggestionList.ItemsSource = suggestions;
        SuggestionList.SelectedIndex = -1;
        SuggestionPopup.IsOpen = suggestions.Count > 0;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ViewModel?.PropertyChanged += OnPropertyChanged;
    }

    private void OnRenameSessionClick(object? sender, RoutedEventArgs e)
    {
        SessionNameBox.Text = ViewModel?.SelectedSession.Name;
        FlyoutBase.ShowAttachedFlyout(SessionMenuButton);
        SessionNameBox.SelectAll();
        SessionNameBox.Focus();
    }

    private void OnSessionNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter && ViewModel is { } viewModel)
        {
            viewModel.SelectedSession.Name = SessionNameBox.Text ?? string.Empty;
            FlyoutBase.GetAttachedFlyout(SessionMenuButton)?.Hide();
            e.Handled = true;
        }
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not nameof(MainViewModel.SelectedNode) || TestList.SelectedItems is not { } selected)
        {
            return;
        }

        var node = ViewModel?.SelectedNode;

        // The current row of a selection of several rows keeps the others.
        if (node is null ? selected.Count > 0 : !selected.Contains(node))
        {
            TestList.SelectedItem = node;
        }

        if (node is not null)
        {
            TestList.ScrollIntoView(node);
        }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is { } viewModel && TestList.SelectedItems is { } selected)
        {
            viewModel.Select([.. selected.OfType<TestNode>()], [.. e.AddedItems.OfType<TestNode>()]);
        }
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        // The change of a completion is not typing, and other changes come from the code, such as the button that clears the filter.
        if (SearchBox.Text == _completedText)
        {
            return;
        }

        _completedText = null;

        if (SearchBox.IsKeyboardFocusWithin)
        {
            ShowSuggestions();
        }
    }

    private void OnSearchGotFocus(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(SearchBox.Text))
        {
            ShowSuggestions();
        }
    }

    private void OnSearchLostFocus(object? sender, RoutedEventArgs e)
    {
        SuggestionPopup.IsOpen = false;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (!AreSuggestionsOpen)
        {
            if (e.Key is Key.Down && e.KeyModifiers is KeyModifiers.None)
            {
                ShowSuggestions();
                e.Handled = AreSuggestionsOpen;
            }

            return;
        }

        var count = SuggestionList.ItemCount;

        switch (e.Key)
        {
            case Key.Down:
                SuggestionList.SelectedIndex = (SuggestionList.SelectedIndex + 1) % count;
                break;
            case Key.Up:
                SuggestionList.SelectedIndex = SuggestionList.SelectedIndex <= 0 ? count - 1 : SuggestionList.SelectedIndex - 1;
                break;
            case Key.Enter when SuggestionList.SelectedItem is SearchSuggestion highlighted:
                Complete(highlighted);
                break;
            case Key.Tab when (SuggestionList.SelectedItem ?? SuggestionList.Items[0]) is SearchSuggestion first:
                Complete(first);
                break;
            case Key.Escape:
                SuggestionPopup.IsOpen = false;
                break;
            default:
                return;
        }

        e.Handled = true;

        if (SuggestionList.SelectedIndex >= 0)
        {
            SuggestionList.ScrollIntoView(SuggestionList.SelectedIndex);
        }
    }

    private void OnSuggestionPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Control { DataContext: SearchSuggestion suggestion })
        {
            e.Handled = true;
            Complete(suggestion);
        }
    }

    /// <summary>Replaces the last word with the choice. A key is followed by its values.</summary>
    private void Complete(SearchSuggestion suggestion)
    {
        _completedText = suggestion.Text;
        SearchBox.Text = suggestion.Text;
        SearchBox.CaretIndex = suggestion.Text.Length;
        SearchBox.Focus();

        if (suggestion.IsKey)
        {
            ShowSuggestions();
        }
        else
        {
            SuggestionPopup.IsOpen = false;
        }
    }

    private void OnArrowPressed(object? sender, PointerPressedEventArgs e)
    {
        Toggle(sender);
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ViewModel is { SelectedNode.Test: not null } viewModel)
        {
            viewModel.OpenSource.Command.Execute(null);
        }
        else
        {
            Toggle(sender);
        }
    }

    private void Toggle(object? sender)
    {
        if (sender is Control { DataContext: TestNode node })
        {
            ViewModel?.SetExpanded(node, !node.IsExpanded);
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { SelectedNode: { } node } viewModel || e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        e.Handled = true;

        if (e.Key is Key.Right)
        {
            viewModel.SetExpanded(node, true);
        }
        else if (node.IsExpanded)
        {
            viewModel.SetExpanded(node, false);
        }
        else if (node.Parent is { } parent)
        {
            viewModel.SelectedNode = parent;
        }
    }
}
