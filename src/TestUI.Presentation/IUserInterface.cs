namespace TestUI.Presentation;

/// <summary>What the view models need from the application that shows them.</summary>
public interface IUserInterface
{
    /// <summary>Runs an action on the user interface thread and completes when it is done.</summary>
    Task InvokeAsync(Action action);

    /// <summary>Lets the user choose files to open.</summary>
    /// <returns>Full paths, or nothing when the user cancels.</returns>
    Task<IReadOnlyList<string>> PickFilesAsync();

    /// <summary>Opens a web page in the browser.</summary>
    Task OpenUriAsync(Uri uri);

    /// <summary>Shows the name and version of the application.</summary>
    Task ShowAboutAsync();

    /// <summary>Closes the window.</summary>
    void Close();
}
