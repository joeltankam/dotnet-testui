using TestUI.Presentation.Tree;

namespace TestUI.Presentation;

/// <summary>Colors of the windows.</summary>
public enum AppTheme
{
    /// <summary>The choice of the operating system.</summary>
    System,

    /// <summary>Light colors.</summary>
    Light,

    /// <summary>Dark colors.</summary>
    Dark,
}

/// <summary>Preferences of the user, shared by every window.</summary>
public sealed record AppSettings
{
    /// <summary>Colors of the windows.</summary>
    public AppTheme Theme { get; init; }

    /// <summary>Identifier of the preferred editor, or null for the best guess.</summary>
    public string? Editor { get; init; }

    /// <summary>Levels of the tree.</summary>
    public TestGrouping Grouping { get; init; }

    /// <summary>Order of the tree.</summary>
    public TestSorting Sorting { get; init; }

    /// <summary>Opened files, latest first.</summary>
    // A saved file without this property sets it to null.
    public IReadOnlyList<string> RecentFiles { get; init => field = value ?? []; } = [];

    /// <summary>Size of the window, without the scale of the screen.</summary>
    public WindowSize? Window { get; init; }
}

/// <summary>Size of a window.</summary>
/// <param name="Width">Width when it is not maximized.</param>
/// <param name="Height">Height when it is not maximized.</param>
/// <param name="IsMaximized">Whether it is maximized.</param>
public sealed record WindowSize(double Width, double Height, bool IsMaximized);

/// <summary>Keeps the preferences between two launches.</summary>
public interface ISettingsStore
{
    /// <summary>Reads the preferences, or the default ones when there are none.</summary>
    AppSettings Load();

    /// <summary>Changes the saved preferences. Other windows may have changed them since they were read.</summary>
    void Update(Func<AppSettings, AppSettings> change);

    /// <summary>Finds the sessions saved for a solution, a project or an assembly.</summary>
    /// <returns>Full paths of the session files, oldest first.</returns>
    IReadOnlyList<string> FindSessions(string source);

    /// <summary>Chooses the file of a session of a source, which may not exist yet.</summary>
    string GetSessionFile(string source, string session);

    /// <summary>Forgets a saved session.</summary>
    void DeleteSession(string file);
}
