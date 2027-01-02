using System.ComponentModel;
using System.Windows.Input;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using TestUI.Presentation;

using Windows.System;

using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace TestUI.WinUI;

/// <summary>The native tab headers, with reorder applied atomically to the shared session collection.</summary>
public sealed partial class SessionTabsView : WindowPart
{
    private TestSession? _selectionBeforeDrag;
    private bool _isReordering;

    /// <summary>Creates the session strip.</summary>
    public SessionTabsView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnViewModelChanged()
    {
        Bindings.Update();
        SessionTabs.SelectedItem = ViewModel.SelectedSession;
        ViewModel.PropertyChanged += OnPropertyChanged;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedSession))
        {
            SessionTabs.SelectedItem = ViewModel.SelectedSession;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        DispatcherQueue.TryEnqueue(UpdateSelectedDividerJoin);
        if (!_isReordering && SessionTabs.SelectedItem is TestSession session)
        {
            ViewModel.SelectedSession = session;
        }
    }

    private void OnAddTabButtonClick(TabView sender, object args)
    {
        ViewModel.NewSession.Command.Execute(null);
    }

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Item is TestSession session)
        {
            ViewModel.CloseSessionCommand.Execute(session);
        }
    }

    private void OnTabLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not TabViewItem { Tag: TestSession session } tab)
        {
            return;
        }

        ThickenDividerSegments(tab);
        if (tab.IsSelected)
        {
            UpdateDividerSegments(tab);
        }

        var menu = new MenuFlyout();
        PopulateMenu(menu, session);
        menu.Opening += (_, _) => PopulateMenu(menu, session);
        tab.ContextFlyout = menu;
    }

    private void OnTabStripSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ThickenDividerSegments(SessionTabs);
    }

    private void UpdateSelectedDividerJoin()
    {
        if (SessionTabs.SelectedItem is { } session && SessionTabs.ContainerFromItem(session) is TabViewItem tab)
        {
            UpdateDividerSegments(tab);
        }
    }

    private static void UpdateDividerSegments(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is ShapePath { Name: "LeftRadiusRenderArc" or "RightRadiusRenderArc" } arc)
            {
                // The native flares bridge a one-pixel divider. Use a square join for the thicker stroke.
                arc.Data = new RectangleGeometry { Rect = new Windows.Foundation.Rect(arc.Name == "LeftRadiusRenderArc" ? 2 : 0, 2, 2, 2) };
            }
            else
            {
                UpdateDividerSegments(child);
            }
        }
    }

    // The native selection states already open the divider under the active tab.
    private static void ThickenDividerSegments(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is Border { Name: "BottomBorderLine" or "LeftBottomBorderLine" or "RightBottomBorderLine" } segment)
            {
                segment.Height = 2;
            }
            else if (child is not TabViewItem)
            {
                ThickenDividerSegments(child);
            }
        }
    }

    private void PopulateMenu(MenuFlyout menu, TestSession session)
    {
        menu.Items.Clear();
        menu.Items.Add(new MenuFlyoutItem
        {
            Text = Strings.ActionRenameSession,
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => BeginRename(session)),
        });
        menu.Items.Add(Item(Strings.ActionDuplicateSession, ViewModel.DuplicateSessionCommand));
        menu.Items.Add(Item(Strings.ActionSaveSession, ViewModel.SaveSessionCommand));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(Strings.ActionRunAll, ViewModel.RunAllInSessionCommand));
        menu.Items.Add(Item(session.IsStopping ? Strings.ActionForceStop : Strings.ActionStop, ViewModel.StopSessionCommand));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(Strings.ActionCloseSession, ViewModel.CloseSessionCommand));
        menu.Items.Add(Item(Strings.ActionCloseOtherSessions, ViewModel.CloseOtherSessionsCommand));
        menu.Items.Add(Item(Strings.ActionCloseSessionsToTheRight, ViewModel.CloseSessionsToTheRightCommand));
        MenuFlyoutItem Item(string label, ICommand command)
        {
            return new MenuFlyoutItem { Text = label, Command = command, CommandParameter = session };
        }
    }

    private void OnTabDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TestSession session })
        {
            BeginRename(session);
            e.Handled = true;
        }
    }

    private void BeginRename(TestSession session)
    {
        ViewModel.RenameSessionCommand.Execute(session);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (SessionTabs.ContainerFromItem(session) is { } tab && FindEditor(tab) is { } editor)
            {
                editor.Focus(FocusState.Programmatic);
                editor.SelectAll();
            }
        });
    }

    private static TextBox? FindEditor(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is TextBox editor)
            {
                return editor;
            }

            if (FindEditor(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    private void OnRenameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: TestSession session } editor)
        {
            return;
        }

        if (e.Key is VirtualKey.Enter)
        {
            session.RenameText = editor.Text;
            session.CommitRename();
        }
        else if (e.Key is VirtualKey.Escape)
        {
            session.CancelRename();
        }
        else
        {
            return;
        }

        (SessionTabs.ContainerFromItem(session) as Control)?.Focus(FocusState.Programmatic);
        e.Handled = true;
    }

    private void OnRenameLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: TestSession { IsRenaming: true } session } editor)
        {
            session.RenameText = editor.Text;
            session.CommitRename();
        }
    }

    private void OnTabDragStarting(TabView sender, TabViewTabDragStartingEventArgs args)
    {
        args.Cancel = args.Item is not TestSession { IsRenaming: false };
        _isReordering = !args.Cancel;
        _selectionBeforeDrag = ViewModel.SelectedSession;
    }

    private void OnTabDragCompleted(TabView sender, TabViewTabDragCompletedEventArgs args)
    {
        try
        {
            SessionTabs.SelectedItem = _selectionBeforeDrag is { } selected && ViewModel.Sessions.Contains(selected)
                ? selected : ViewModel.SelectedSession;
        }
        finally
        {
            _isReordering = false;
            _selectionBeforeDrag = null;
        }
    }
}
