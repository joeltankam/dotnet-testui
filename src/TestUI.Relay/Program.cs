// Started by "dotnet test" in place of a Microsoft.Testing.Platform application. It gives the name of the pipe of the SDK
// to TestUI, receives the name of another pipe, and starts the application with that one. TestUI then forwards everything
// between the two pipes. This program knows nothing about the protocol.

using System.Diagnostics;
using System.IO.Pipes;

const string PipeOption = "--dotnet-test-pipe";

var arguments = args[1..];
var option = Array.IndexOf(arguments, PipeOption);
var testUI = Environment.GetEnvironmentVariable("TESTUI_PIPE");

if (testUI is not null && option >= 0 && option + 1 < arguments.Length)
{
    using var pipe = new NamedPipeClientStream(".", testUI, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
    pipe.Connect(5000);
    using var writer = new BinaryWriter(pipe);
    using var reader = new BinaryReader(pipe);
    writer.Write(arguments[option + 1]);
    writer.Flush();
    arguments[option + 1] = reader.ReadString();
}

// The hook is only for this process, not for what the tests may start.
var startInfo = new ProcessStartInfo(args[0], arguments);
startInfo.Environment.Remove("CustomAfterMicrosoftCommonTargets");
startInfo.Environment.Remove("TESTUI_PIPE");
startInfo.Environment.Remove("TESTUI_RELAY");

using var process = Process.Start(startInfo)!;
process.WaitForExit();

return process.ExitCode;
