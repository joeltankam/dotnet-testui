using System.Globalization;

namespace TestUI.Hosting;

/// <summary>Saves unexpected errors to a file that a user can attach to a problem report.</summary>
public static class CrashLog
{
    /// <summary>The file, next to the settings.</summary>
    public static string File { get; } = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultFile)!, "crash.log");

    /// <summary>Saves the errors that end the process.</summary>
    public static void Start()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject);
    }

    /// <summary>Replaces the content of the file.</summary>
    public static void Write(object error)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:u}\n{Environment.OSVersion}\n\n{error}\n"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The process is ending: nothing is left to do.
        }
    }
}
