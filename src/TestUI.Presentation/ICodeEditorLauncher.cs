using TestUI.Contracts;

namespace TestUI.Presentation;

/// <summary>A code editor found on this computer.</summary>
/// <param name="Id">Identifier for the settings.</param>
/// <param name="Name">Name to display.</param>
public sealed record CodeEditor(string Id, string Name);

/// <summary>Opens source files in the editor of the user.</summary>
public interface ICodeEditorLauncher
{
    /// <summary>Finds the installed editors, the best guess first. It can take a moment.</summary>
    Task<IReadOnlyList<CodeEditor>> FindEditorsAsync();

    /// <summary>Opens a file at a line.</summary>
    /// <param name="editor">Identifier of the editor.</param>
    /// <param name="location">File and line.</param>
    /// <exception cref="InvalidOperationException">The editor could not start.</exception>
    Task OpenAsync(string editor, SourceLocation location);
}
