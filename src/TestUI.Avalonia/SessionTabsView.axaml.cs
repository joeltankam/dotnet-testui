using System.Windows.Input;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>Compact session headers; behavior is shared through the presentation commands.</summary>
internal sealed partial class SessionTabsView : UserControl
{
    private TestSession? _pressedSession;
    private TestSession? _selectionBeforeDrag;
    private Point _pressPosition;
    private bool _isDragging;

    public SessionTabsView()
    {
        InitializeComponent();
        SessionStrip.AddHandler(PointerPressedEvent, OnTabPointerPressed, RoutingStrategies.Tunnel);
        SessionStrip.AddHandler(PointerMovedEvent, OnTabPointerMoved, RoutingStrategies.Tunnel);
        SessionStrip.AddHandler(PointerReleasedEvent, OnTabPointerReleased, RoutingStrategies.Tunnel);
        SessionStrip.PointerCaptureLost += (_, _) => ResetDrag();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SessionScroll.MaxWidth = Math.Max(0, e.NewSize.Width - 32);
    }

    private static TabStripItem? FindTab(object? source)
    {
        return (source as Visual)?.GetSelfAndVisualAncestors().OfType<TabStripItem>().FirstOrDefault();
    }

    private void OnTabCloseClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TestSession session } && ViewModel is { } viewModel)
        {
            viewModel.CloseSessionCommand.Execute(session);
            e.Handled = true;
        }
    }

    private void OnTabContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var tab = FindTab(e.Source) ?? SessionStrip.ContainerFromItem(SessionStrip.SelectedItem!) as TabStripItem;

        if (tab?.DataContext is not TestSession session || ViewModel is not { } viewModel)
        {
            return;
        }

        var stop = Item(Strings.ActionStop, viewModel.StopSessionCommand);
        var menu = new ContextMenu
        {
            Items =
            {
                new MenuItem { Header = Strings.ActionRenameSession, Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => BeginRename(session)) },
                Item(Strings.ActionDuplicateSession, viewModel.DuplicateSessionCommand),
                Item(Strings.ActionSaveSession, viewModel.SaveSessionCommand),
                new Separator(),
                Item(Strings.ActionRunAll, viewModel.RunAllInSessionCommand),
                stop,
                new Separator(),
                Item(Strings.ActionCloseSession, viewModel.CloseSessionCommand),
                Item(Strings.ActionCloseOtherSessions, viewModel.CloseOtherSessionsCommand),
                Item(Strings.ActionCloseSessionsToTheRight, viewModel.CloseSessionsToTheRightCommand),
            },
        };
        menu.Opening += (_, _) => stop.Header = session.IsStopping ? Strings.ActionForceStop : Strings.ActionStop;
        tab.ContextMenu = menu;
        menu.Open(tab);
        e.Handled = true;

        MenuItem Item(string label, ICommand command)
        {
            return new MenuItem { Header = label, Command = command, CommandParameter = session };
        }
    }

    private void OnTabDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: TestSession session })
        {
            BeginRename(session);
            e.Handled = true;
        }
    }

    private void BeginRename(TestSession session)
    {
        ViewModel?.RenameSessionCommand.Execute(session);
        Dispatcher.UIThread.Post(() =>
        {
            if (SessionStrip.ContainerFromItem(session) is Control tab &&
                tab.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } editor)
            {
                editor.Focus();
                editor.SelectAll();
            }
        }, DispatcherPriority.Loaded);
    }

    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: TestSession session } editor)
        {
            return;
        }

        if (e.Key is Key.Enter)
        {
            session.RenameText = editor.Text ?? string.Empty;
            session.CommitRename();
        }
        else if (e.Key is Key.Escape)
        {
            session.CancelRename();
        }
        else
        {
            return;
        }

        SessionStrip.ContainerFromItem(session)?.Focus();
        e.Handled = true;
    }

    private void OnRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: TestSession { IsRenaming: true } session } editor)
        {
            session.RenameText = editor.Text ?? string.Empty;
            session.CommitRename();
        }
    }

    private void OnTabPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ResetDrag();
        if (FindTab(e.Source)?.DataContext is not TestSession session || ViewModel is not { } viewModel)
        {
            return;
        }

        var point = e.GetCurrentPoint(SessionStrip);
        if (point.Properties.IsMiddleButtonPressed)
        {
            viewModel.CloseSessionCommand.Execute(session);
            e.Handled = true;
        }
        else if (point.Properties.IsRightButtonPressed)
        {
            // A context action on an inactive tab must not switch the displayed results.
            e.Handled = true;
        }
        else if (point.Properties.IsLeftButtonPressed && !session.IsRenaming &&
                 !(e.Source as Visual)!.GetSelfAndVisualAncestors().Any(control => control is Button))
        {
            if (e.ClickCount == 2)
            {
                BeginRename(session);
                e.Handled = true;
                return;
            }

            _pressedSession = session;
            _selectionBeforeDrag = viewModel.SelectedSession;
            _pressPosition = e.GetPosition(this);
            e.Handled = true;
        }
    }

    private void OnTabPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedSession is not { } session || ViewModel is not { } viewModel)
        {
            return;
        }

        var position = e.GetPosition(this);
        if (!_isDragging)
        {
            if (Math.Abs(position.X - _pressPosition.X) < 6)
            {
                return;
            }

            _isDragging = true;
            e.Pointer.Capture(SessionStrip);
            viewModel.SelectedSession = _selectionBeforeDrag!;
        }

        if (position.X < 16 || position.X > SessionScroll.Bounds.Width - 16)
        {
            SessionScroll.Offset = new Vector(SessionScroll.Offset.X + (position.X < 16 ? -12 : 12), 0);
        }

        var slot = viewModel.Sessions.Count;
        for (var index = 0; index < viewModel.Sessions.Count; index++)
        {
            if (SessionStrip.ContainerFromIndex(index) is { } tab &&
                tab.TranslatePoint(new Point(tab.Bounds.Width / 2, 0), this) is { } center && position.X < center.X)
            {
                slot = index;
                break;
            }
        }

        var from = viewModel.Sessions.IndexOf(session);
        var to = slot > from ? slot - 1 : slot;
        if (from != to)
        {
            viewModel.MoveSession(from, to);
        }

        e.Handled = true;
    }

    private void OnTabPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isDragging)
        {
            e.Handled = true;
            e.Pointer.Capture(null);
        }
        else if (_pressedSession is { } session && ViewModel is { } viewModel &&
                 SessionStrip.ContainerFromItem(session) is { } tab &&
                 new Rect(tab.Bounds.Size).Contains(e.GetPosition(tab)))
        {
            viewModel.SelectedSession = session;
            tab.Focus();
        }

        ResetDrag();
    }

    private void ResetDrag()
    {
        _pressedSession = null;
        _selectionBeforeDrag = null;
        _isDragging = false;
    }

    private void OnTabWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        SessionScroll.Offset = new Vector(SessionScroll.Offset.X - (e.Delta.X + e.Delta.Y) * 48, 0);
        e.Handled = true;
    }
}
