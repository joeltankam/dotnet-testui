using System.ComponentModel;

using TestUI.Hosting;
using TestUI.Tool;

if (args is ["-h" or "--help" or "-?"])
{
    Console.WriteLine("""
        Explore and run .NET tests in a window.

        Usage:
          dotnet testui                             Open an empty window
          dotnet testui <arguments of dotnet test>  Open a window and run the tests

        Examples:
          dotnet testui .
          dotnet testui MyApp.slnx -c Release
          dotnet testui --project tests/MyApp.Tests --filter "Name~Order"

        The command returns at once and does not report failed tests. Use dotnet test in scripts.
        Run "dotnet test --help" for the arguments.
        """);
    return 0;
}

var request = new LaunchRequest(Environment.CurrentDirectory, args);

if (await LaunchChannel.TrySendAsync(request, CancellationToken.None))
{
    return 0;
}

try
{
    WindowLauncher.Start(request);
    return 0;
}
catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
