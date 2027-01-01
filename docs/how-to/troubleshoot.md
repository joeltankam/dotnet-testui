# Solve problems

Start with the **log** (Ctrl+L). It contains the build commands, the messages of the test processes, and the reason of each error.

## No tests appear

| What you see | Cause | Solution |
| --- | --- | --- |
| *Not built* next to a project | There is no assembly for the current configuration | Press Ctrl+B |
| *Changed since the last build* next to a project | A source file is newer than the assembly, so runs use old code | Press Ctrl+B |
| *Could not be read, see the log* | The test application did not start or failed | Read the log. Then run the same project with `dotnet test` |
| *No test project was found* in the log | The file contains no test project | See what each framework needs in [Supported frameworks](../reference/supported-frameworks.md) |
| *No test matches the filter* | A search or a counter is active | Choose **Clear filter** |

## The results are old

TestUI runs the last build. Press **Ctrl+B** after a code change.

A run does not build when you start it from the window. Runs started from the command line do, unless you add `--no-build`.

## Windows blocks the app or the tests

*An Application Control policy has blocked this file* can come from Smart App Control, a Windows 11 feature that blocks unknown programs without a signature. It can block TestUI, which is not signed yet, and also your own test assemblies, with or without TestUI.

When Windows blocks a test application, the project shows an error that says so in the execution log, instead of an empty project.

The NuGet.org package signature and the GitHub build attestation are not Windows code signatures. Check the blocked file in Windows Security. On a managed device, contact your administrator. Do not disable system-wide protection to run TestUI.

## A source file does not open

- Check the editor in the [settings](../reference/settings.md).
- A frame has no link when its file does not exist on your computer, for example in a library from NuGet.

## The window does not open

Run the command again and look for an error in the terminal. Then check:

- `dotnet --version` prints 10.0 or later.
- On Linux, a graphical session is running.
- `dotnet tool update -g dotnet-testui` installs the latest version.

## TestUI closed unexpectedly

The error is in `crash.log`, next to the [settings file](../reference/settings.md#where-they-are-saved). Check it for private information, then [report the problem](https://github.com/joeltankam/dotnet-testui/issues/new/choose) with it.
