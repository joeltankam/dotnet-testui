using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using TestUI.Presentation;
using TestUI.Presentation.Tree;

namespace TestUI.Desktop;

/// <summary>The test tree with its search box and counters.</summary>
internal sealed partial class TestsView : UserControl
{
    public TestsView()
    {
        InitializeComponent();
        TestList.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>Moves the keyboard focus to the search box.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ViewModel?.PropertyChanged += OnPropertyChanged;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedNode) && ViewModel?.SelectedNode is { } node)
        {
            TestList.ScrollIntoView(node);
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
