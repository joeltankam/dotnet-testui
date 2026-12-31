using System.Text.Json;
using System.Text.Json.Serialization;

using TestUI.Presentation;

namespace TestUI.Hosting;

/// <summary>Keeps the preferences of the user in a JSON file.</summary>
public sealed class SettingsStore : ISettingsStore
{
    private readonly string _file;

    /// <summary>Uses a file, which does not have to exist.</summary>
    public SettingsStore(string file)
    {
        _file = file;
    }

    /// <summary>The file of the current user.</summary>
    public static string DefaultFile { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "TestUI",
        "settings.json");

    /// <inheritdoc />
    public AppSettings Load()
    {
        try
        {
            return Read();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // Preferences are not worth an error: without a readable file, the default ones apply.
            return new AppSettings();
        }
    }

    /// <inheritdoc />
    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        try
        {
            AppSettings settings;

            try
            {
                settings = Read();
            }
            catch (JsonException)
            {
                // Someone edited the file by hand. Keep it, so that a typing error does not lose everything.
                File.Copy(_file, $"{_file}.invalid", overwrite: true);
                settings = new AppSettings();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);

            // Another window never reads half a file.
            var temporary = $"{_file}.{Environment.ProcessId}.tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(change(settings), SettingsJsonContext.Default.AppSettings));
            File.Move(temporary, _file, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The choice still applies to this window. Saving without the other choices would erase them.
        }
    }

    private AppSettings Read()
    {
        return File.Exists(_file) ? JsonSerializer.Deserialize(File.ReadAllBytes(_file), SettingsJsonContext.Default.AppSettings) ?? new AppSettings() : new AppSettings();
    }
}
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
