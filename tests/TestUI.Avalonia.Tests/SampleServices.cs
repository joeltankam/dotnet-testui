using TestUI.Contracts;
using TestUI.Presentation;

namespace TestUI.Desktop.Tests;

/// <summary>Settings that are not saved.</summary>
internal sealed class SampleSettings : ISettingsStore
{
    private AppSettings _settings = new() { RecentFiles = ["/home/ada/shop/Shop.slnx", "/home/ada/invoices/tests/Invoices.Tests/Invoices.Tests.csproj"] };

    public AppSettings Load()
    {
        return _settings;
    }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        _settings = change(_settings);
    }

    public IReadOnlyList<string> FindSessions(string source)
    {
        return [];
    }

    public string GetSessionFile(string source, string session)
    {
        return Path.Combine(Path.GetTempPath(), session + MainViewModel.SessionFileExtension);
    }

    public void DeleteSession(string file)
    {
    }
}

/// <summary>Editors that do not open.</summary>
internal sealed class SampleEditors : ICodeEditorLauncher
{
    public Task<IReadOnlyList<CodeEditor>> FindEditorsAsync()
    {
        return Task.FromResult<IReadOnlyList<CodeEditor>>([new CodeEditor("vscode", "Visual Studio Code"), new CodeEditor("default", "Default app of the system")]);
    }

    public Task OpenAsync(string editor, SourceLocation location)
    {
        return Task.CompletedTask;
    }
}
