using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using TestUI.Presentation;
using TestUI.Presentation.Tree;

using Windows.System;

namespace TestUI.WinUI;

/// <summary>The test tree with its search box and counters.</summary>
public sealed partial class TestsView : WindowPart
{
    /// <summary>Creates the view.</summary>
    public TestsView()
    {
        InitializeComponent();
    }

    /// <summary>Moves the keyboard focus to the search box.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus(FocusState.Keyboard);
    }

    /// <inheritdoc />
    protected override void OnViewModelChanged()
    {
        Bindings.Update();
        SessionBox.SelectedItem = ViewModel.SelectedSession;
        ViewModel.PropertyChanged += OnPropertyChanged;
    }

    private void OnSessionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SessionBox.SelectedItem is TestSession session)
        {
            ViewModel.SelectedSession = session;
        }
    }

    private void OnRenameSessionClick(object sender, RoutedEventArgs e)
    {
        SessionNameBox.Text = ViewModel.SelectedSession.Name;
        FlyoutBase.ShowAttachedFlyout(SessionMenuButton);
        SessionNameBox.SelectAll();
        SessionNameBox.Focus(FocusState.Programmatic);
    }

    private void OnSessionNameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Enter)
        {
            ViewModel.SelectedSession.Name = SessionNameBox.Text;
            FlyoutBase.GetAttachedFlyout(SessionMenuButton).Hide();
            e.Handled = true;
        }
    }

    private static ListViewItem? FindRow(DependencyObject? element)
    {
        while (element is not null and not ListViewItem)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return element as ListViewItem;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedSession))
        {
            SessionBox.SelectedItem = ViewModel.SelectedSession;
        }

        if (e.PropertyName is not nameof(MainViewModel.SelectedNode))
        {
            return;
        }

        var node = ViewModel.SelectedNode;

        // The current row of a selection of several rows keeps the others.
        if (node is null ? TestList.SelectedItems.Count > 0 : !TestList.SelectedItems.Contains(node))
        {
            TestList.SelectedItem = node;
        }

        if (node is not null)
        {
            TestList.ScrollIntoView(node);
        }
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (e.Reason is AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ShowSuggestions(sender);
        }
    }

    private void OnSearchGotFocus(object sender, RoutedEventArgs e)
    {
        if (SearchBox.Text.Length == 0)
        {
            ShowSuggestions(SearchBox);
        }
    }

    /// <summary>Replaces the last word with the choice. A key is followed by its values.</summary>
    private void OnSearchSuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs e)
    {
        if (e.SelectedItem is not SearchSuggestion suggestion)
        {
            return;
        }

        sender.Text = suggestion.Text;
        sender.ItemsSource = null;

        // Setting the text moves the caret to the start.
        if (FindTextBox(sender) is { } box)
        {
            box.SelectionStart = box.Text.Length;
        }

        if (suggestion.IsKey)
        {
            ShowSuggestions(sender);
        }
    }

    private void ShowSuggestions(AutoSuggestBox box)
    {
        var suggestions = ViewModel.GetSearchSuggestions(box.Text);

        box.ItemsSource = suggestions;
        box.IsSuggestionListOpen = suggestions.Count > 0;
    }

    private static TextBox? FindTextBox(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);

            if (child is TextBox textBox)
            {
                return textBox;
            }

            if (FindTextBox(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.Select([.. TestList.SelectedItems.OfType<TestNode>()], [.. e.AddedItems.OfType<TestNode>()]);
    }

    /// <summary>Selects the row below the pointer, so that the context menu acts on it.</summary>
    private void OnTreeRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (TestList.ItemFromContainer(FindRow(e.OriginalSource as DependencyObject)) is TestNode node)
        {
            ViewModel.SelectedNode = node;
        }
    }

    private void OnArrowTapped(object sender, TappedRoutedEventArgs e)
    {
        Toggle(sender);
    }

    private void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedNode is { Test: not null })
        {
            ViewModel.OpenSource.Command.Execute(null);
        }
        else
        {
            Toggle(sender);
        }
    }

    private void Toggle(object sender)
    {
        if (TestList.ItemFromContainer(FindRow(sender as DependencyObject)) is TestNode node)
        {
            ViewModel.SetExpanded(node, !node.IsExpanded);
        }
    }

    private void OnTreeKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.SelectedNode is not { } node || e.Key is not (VirtualKey.Left or VirtualKey.Right))
        {
            return;
        }

        e.Handled = true;

        if (e.Key is VirtualKey.Right)
        {
            ViewModel.SetExpanded(node, true);
        }
        else if (node.IsExpanded)
        {
            ViewModel.SetExpanded(node, false);
        }
        else if (node.Parent is { } parent)
        {
            ViewModel.SelectedNode = parent;
        }
    }
}
