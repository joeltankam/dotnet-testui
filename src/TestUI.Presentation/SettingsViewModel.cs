using System.Collections.ObjectModel;
using System.Reflection;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TestUI.Presentation;

/// <summary>A file that was opened before.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Open">Opens it again.</param>
/// <param name="Remove">Removes it from the list.</param>
public sealed record RecentFile(string Path, IRelayCommand Open, IRelayCommand Remove)
{
    /// <summary>File name.</summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Folder of the file.</summary>
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
}

/// <summary>The settings page, and everything else that is remembered between two launches.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private const int MaxRecentFiles = 10;

    private readonly ISettingsStore _store;
    private readonly ICodeEditorLauncher _launcher;
    private readonly Action<AppTheme> _applyTheme;
    private readonly Func<string, Task> _openFile;
    private AppSettings _settings;

    internal SettingsViewModel(ISettingsStore store, ICodeEditorLauncher launcher, Action<AppTheme> applyTheme, Func<string, Task> openFile)
    {
        _store = store;
        _launcher = launcher;
        _applyTheme = applyTheme;
        _openFile = openFile;
        _settings = store.Load();
        UpdateRecentFiles();
    }

    /// <summary>Names of the themes, in the order of <see cref="AppTheme"/>.</summary>
    public IReadOnlyList<string> Themes { get; } = [Strings.ThemeSystem, Strings.ThemeLight, Strings.ThemeDark];

    /// <summary>Position of the selected theme.</summary>
    public int ThemeIndex
    {
        get => (int)_settings.Theme;
        set
        {
            // A list without selection reports -1.
            if (value >= 0 && value != ThemeIndex)
            {
                Change(settings => settings with { Theme = (AppTheme)value });
                _applyTheme(_settings.Theme);
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Installed editors.</summary>
    public ObservableCollection<CodeEditor> Editors { get; } = [];

    /// <summary>Position of the preferred editor, or -1 while they are searched.</summary>
    public int EditorIndex
    {
        get => Math.Max(Editors.Count == 0 ? -1 : 0, Editors.ToList().FindIndex(editor => editor.Id == _settings.Editor));
        set
        {
            if (value >= 0 && value != EditorIndex)
            {
                Change(settings => settings with { Editor = Editors[value].Id });
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Files opened before, latest first.</summary>
    public ObservableCollection<RecentFile> RecentFiles { get; } = [];

    /// <summary>Whether <see cref="RecentFiles"/> has a value.</summary>
    public bool HasRecentFiles => RecentFiles.Count > 0;

    /// <summary>Version of the application.</summary>
    public string Version { get; } = GetVersion();

    /// <summary>Size of the window when it was last closed.</summary>
    public WindowSize? WindowSize => _settings.Window;

    /// <summary>Colors of the window.</summary>
    public AppTheme Theme => _settings.Theme;

    internal AppSettings Current => _settings;

    /// <summary>Remembers the size of the window.</summary>
    public void SaveWindowSize(WindowSize size)
    {
        Change(settings => settings with { Window = size });
    }

    internal void Change(Func<AppSettings, AppSettings> change)
    {
        // Other windows can save other choices. They are kept in the file, but this window does not change by itself.
        _settings = change(_settings);
        _store.Update(change);
    }

    internal async Task LoadEditorsAsync()
    {
        foreach (var editor in await _launcher.FindEditorsAsync().ConfigureAwait(true))
        {
            Editors.Add(editor);
        }

        OnPropertyChanged(nameof(EditorIndex));
    }

    internal void AddRecentFiles(IReadOnlyList<string> paths)
    {
        var comparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var added = paths.Except(_settings.RecentFiles.Take(paths.Count), comparer).ToList();

        if (added.Count > 0)
        {
            Change(settings => settings with { RecentFiles = [.. paths.Concat(settings.RecentFiles).Distinct(comparer).Take(MaxRecentFiles)] });
            UpdateRecentFiles();
        }
    }

    internal void ClearRecentFiles()
    {
        Change(settings => settings with { RecentFiles = [] });
        UpdateRecentFiles();
    }

    private static string GetVersion()
    {
        var version = typeof(SettingsViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        var commit = version.IndexOf('+', StringComparison.Ordinal);

        // A few characters are enough to identify a commit.
        return commit < 0 || version.Length <= commit + 8 ? version : version[..(commit + 8)];
    }

    private void UpdateRecentFiles()
    {
        RecentFiles.Clear();

        foreach (var path in _settings.RecentFiles)
        {
            RecentFiles.Add(new RecentFile(path, new AsyncRelayCommand(() => _openFile(path)), new RelayCommand(() => Remove(path))));
        }

        OnPropertyChanged(nameof(HasRecentFiles));
    }

    private void Remove(string path)
    {
        Change(settings => settings with { RecentFiles = [.. settings.RecentFiles.Where(other => other != path)] });
        UpdateRecentFiles();
    }
}
