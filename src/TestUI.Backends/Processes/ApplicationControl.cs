using System.ComponentModel;

namespace TestUI.Backends.Processes;

/// <summary>
/// Recognizes a Windows application control block (Smart App Control, App Control for Business, AppLocker or a software
/// restriction policy), so that it is reported as such rather than as a failed run or a project without tests.
/// </summary>
internal static class ApplicationControl
{
    private const int PolicyViolation = 4551;
    private const int DisabledByPolicy = 1260;

    private static readonly string[] _outputMarkers =
    [
        "Application Control policy has blocked",
        "0x800711C7",
        "blocked by group policy",
        "0x800704EC",
    ];

    public static string Explanation =>
        "Windows application control blocked the test application. Smart App Control or an App Control policy does "
        + "not allow unsigned binaries that were just built. Turn Smart App Control off, or ask your administrator to "
        + "allow the build output, then run again.";

    public static bool IsBlock(Win32Exception exception)
    {
        return exception.NativeErrorCode is PolicyViolation or DisabledByPolicy;
    }

    public static bool IsBlock(string output)
    {
        return _outputMarkers.Any(marker => output.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
