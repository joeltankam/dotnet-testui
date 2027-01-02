namespace TestUI.Presentation;

/// <summary>What the view models need from the application that shows them.</summary>
public interface IUserInterface
{
    /// <summary>Runs an action on the user interface thread and completes when it is done.</summary>
    Task InvokeAsync(Action action);

    /// <summary>Lets the user choose files to open.</summary>
    /// <returns>Full paths, or nothing when the user cancels.</returns>
    Task<IReadOnlyList<string>> PickFilesAsync();

    /// <summary>Lets the user choose where to save a session.</summary>
    /// <param name="name">Suggested name of the file, without its extension.</param>
    /// <returns>Full path of the file, or null when the user cancels.</returns>
    Task<string?> PickSessionFileAsync(string name);

    /// <summary>Asks the user to confirm a destructive session action; dismissal cancels it.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirm);

    /// <summary>Opens a web page in the browser.</summary>
    Task OpenUriAsync(Uri uri);

    /// <summary>Opens a file with the application that the system chooses for it.</summary>
    Task OpenFileAsync(string path);

    /// <summary>Puts a text in the clipboard.</summary>
    Task CopyAsync(string text);

    /// <summary>Changes the colors of the window.</summary>
    void ApplyTheme(AppTheme theme);

    /// <summary>Closes the window.</summary>
    void Close();
}
