# TestUI

Explore and run .NET tests in a native desktop window. Start it with the arguments of `dotnet test`.

![TestUI showing a failed test](https://raw.githubusercontent.com/joeltankam/dotnet-testui/master/docs/images/window-dark.png)

## Install

```sh
dotnet tool install -g dotnet-testui
dotnet testui --version
```

Use the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows, macOS or Linux (x64 or Arm64). Install `dotnet-testui`, not a platform package. The SDK selects the right one.

To upgrade, run `dotnet tool update -g dotnet-testui`. To remove it, run `dotnet tool uninstall -g dotnet-testui`.

## Use

```sh
dotnet testui                        # an empty window, to open or drop files
dotnet testui .                      # build and run the tests of the current folder
dotnet testui MyApp.slnx -c Release  # any arguments of dotnet test
```

## Features

- One tree with every test, its live status and its duration.
- Failures with a comparison of expected and actual values, the code that failed, stack frames that open in your editor, output and attachments.
- Run all, select multiple tests or groups, rerun failures, or run until a failure.
- Search suggestions for filters such as `is:failed cat:slow`, grouping and sorting.
- NUnit, MSTest, xUnit v3 and TUnit, on Microsoft.Testing.Platform and VSTest. Nothing is added to your projects.
- WinUI 3 on Windows, Avalonia on macOS and Linux, light and dark.

## Learn more

- [Get started](https://github.com/joeltankam/dotnet-testui/blob/master/docs/tutorials/get-started.md)
- [Troubleshoot startup, including Windows application control](https://github.com/joeltankam/dotnet-testui/blob/master/docs/how-to/troubleshoot.md)
- [Documentation](https://github.com/joeltankam/dotnet-testui/tree/master/docs)
- [Releases](https://github.com/joeltankam/dotnet-testui/releases)
- [Report a problem](https://github.com/joeltankam/dotnet-testui/issues)
