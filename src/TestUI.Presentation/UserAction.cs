using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TestUI.Presentation;

/// <summary>Meaning of an icon. Each application draws it in its own style.</summary>
public enum ActionIcon
{
    /// <summary>No icon.</summary>
    None,

    /// <summary>Open a file.</summary>
    Open,

    /// <summary>Build.</summary>
    Build,

    /// <summary>Refresh.</summary>
    Refresh,

    /// <summary>Run everything.</summary>
    RunAll,

    /// <summary>Run the selection.</summary>
    Run,

    /// <summary>Run again.</summary>
    Repeat,

    /// <summary>Stop.</summary>
    Stop,

    /// <summary>Stop immediately.</summary>
    ForceStop,

    /// <summary>Execution log.</summary>
    Log,

    /// <summary>Run what failed.</summary>
    RunFailed,

    /// <summary>Run until a failure.</summary>
    RunUntilFailure,

    /// <summary>Open in the editor.</summary>
    Code,

    /// <summary>Copy.</summary>
    Copy,

    /// <summary>Settings.</summary>
    Settings,

    /// <summary>Group.</summary>
    Group,

    /// <summary>Sort.</summary>
    Sort,
}

/// <summary>A command with everything needed to show it. The menu bar and the toolbar share the same objects.</summary>
public sealed class UserAction : ObservableObject
{
    private string _label;
    private ActionIcon _icon;

    internal UserAction(string label, ActionIcon icon, string shortcut, IRelayCommand command)
    {
        _label = label;
        _icon = icon;
        Shortcut = shortcut;
        Command = command;
    }

    /// <summary>What it does, in one or two words.</summary>
    public string Label
    {
        get => _label;
        internal set
        {
            if (SetProperty(ref _label, value))
            {
                OnPropertyChanged(nameof(ToolTip));
            }
        }
    }

    /// <summary>Icon of the toolbar.</summary>
    public ActionIcon Icon
    {
        get => _icon;
        internal set => SetProperty(ref _icon, value);
    }

    /// <summary>
    /// Keys such as <c>Ctrl+Shift+R</c>, or an empty string. <c>Ctrl</c> stands for the main modifier key of the system.
    /// </summary>
    public string Shortcut { get; }

    /// <summary>Label and shortcut, needed when the toolbar shows only icons.</summary>
    public string ToolTip => Shortcut.Length == 0 ? Label : $"{Label} ({(OperatingSystem.IsMacOS() && !Shortcut.EndsWith("+Tab", StringComparison.Ordinal) ? Shortcut.Replace("Ctrl", "⌘", StringComparison.Ordinal) : Shortcut)})";

    /// <summary>The command to execute.</summary>
    public IRelayCommand Command { get; }
}
