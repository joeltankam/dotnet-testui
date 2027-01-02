<div align="center">

<img src="assets/icon.png" alt="" width="96" height="96">

# TestUI

**Explore and run .NET tests in a native desktop window.**<br>
Start it with the arguments of `dotnet test`.

[![CI](https://github.com/joeltankam/dotnet-testui/actions/workflows/ci.yml/badge.svg)](https://github.com/joeltankam/dotnet-testui/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/dotnet-testui)](https://www.nuget.org/packages/dotnet-testui)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Windows, macOS, Linux](https://img.shields.io/badge/Windows%20%7C%20macOS%20%7C%20Linux-555)

[Get started](docs/tutorials/get-started.md) · [Documentation](docs/README.md) · [Releases](https://github.com/joeltankam/dotnet-testui/releases) · [Report a problem](https://github.com/joeltankam/dotnet-testui/issues)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/window-dark.png">
  <img src="docs/images/window-light.png" alt="TestUI during a run: a test tree with live results on the left, and a failed test with its message, comparison and source code on the right">
</picture>

<sub>TestUI in the middle of a run. The pictures show the Avalonia window of macOS and Linux. On Windows 11, the same layout is made of WinUI 3 controls.</sub>

</div>

## Why

`dotnet test` prints a list. An IDE shows a tree, but you need the IDE. TestUI gives you the tree, live results and readable failures for any .NET repository, next to the editor and terminal you already use.

It contains **no test engine**. The official platforms, [Microsoft.Testing.Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro) and VSTest, find and run your tests. Nothing is added to your projects.

## Install

Use the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows, macOS or Linux (x64 or Arm64).

For the latest stable release from NuGet.org:

```sh
dotnet tool install -g dotnet-testui
dotnet testui --version
```

To upgrade, run `dotnet tool update -g dotnet-testui`. Install only the main tool; the SDK picks the package for your system. [Troubleshoot installation and startup](docs/how-to/troubleshoot.md).

## Use

```sh
dotnet testui                                  # an empty window, to open or drop files
dotnet testui .                                # build and run the tests of this folder
dotnet testui MyApp.slnx -c Release            # any arguments of dotnet test
dotnet testui . --filter "Category=Fast"
```

The window opens and your terminal is free again. A second launch in the same repository reuses the window.

## Features

| | |
| --- | --- |
| **One tree** | Every test with its live status and duration. Its view model is tested with 50,000 tests |
| **[Search](docs/reference/search.md)** | `is:failed cat:slow -class:Cart`, suggestions while you type, CamelHumps, counters that filter with a click, grouping and sorting |
| **[Readable failures](docs/how-to/investigate-failures.md)** | Comparison of expected and actual values, the code that failed, your own stack frames first, the output and the attached files |
| **Live results** | A progress bar, a count per group, and a note on tests that may be hanging |
| **Your editor** | Open tests and stack frames in Visual Studio, Visual Studio Code, Cursor or Rider |
| **[Fast reruns](docs/how-to/run-tests.md)** | Run what failed, the rows you selected, the last run again, or until something fails |
| **[Session tabs](docs/how-to/run-tests.md#work-in-several-sessions)** | Keep independent results in tabs, save sessions to reopen later, and inspect read-only TRX results |
| **[Open anything](docs/how-to/open-tests.md)** | Solutions, projects and built assemblies, from the command line, a dialog or a drop |
| **Native look** | WinUI 3 with Mica on Windows 11, [Avalonia](https://avaloniaui.net) on macOS and Linux, light and dark |
| **[Keyboard](docs/reference/keyboard-shortcuts.md)** | Shortcuts for everything you do often |

<img src="docs/images/search-light.png" alt="The search box suggests the keys of the search syntax while you type" width="720">

*The search box suggests the syntax while you type.*

### Supported tests

| | Microsoft.Testing.Platform | VSTest |
| --- | --- | --- |
| NUnit | Tested | Tested |
| MSTest | Tested | Expected to work |
| xUnit v3 | Tested | Expected to work |
| TUnit | Tested | Not available |

*Tested* means that automated tests cover it. Details are in [Supported frameworks](docs/reference/supported-frameworks.md).

## Documentation

- **Learn:** [Get started](docs/tutorials/get-started.md)
- **Do:** [Open tests](docs/how-to/open-tests.md) · [Run tests](docs/how-to/run-tests.md) · [Investigate failures](docs/how-to/investigate-failures.md) · [Solve problems](docs/how-to/troubleshoot.md)
- **Look up:** [Command line](docs/reference/command-line.md) · [Search](docs/reference/search.md) · [Keyboard shortcuts](docs/reference/keyboard-shortcuts.md) · [Settings](docs/reference/settings.md) · [Upcoming features](docs/reference/upcoming-features.md)
- **Understand:** [Questions and answers](docs/explanation/faq.md) · [Architecture](docs/architecture.md)

## Contributing

Ideas, bug reports and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to build, test and try the app. Report vulnerabilities as described in the [security policy](SECURITY.md).

## Thanks

[ReSharper](https://www.jetbrains.com/resharper/features/unit_testing.html) set the standard for test windows, and [Labcoat](https://github.com/eriklieben/labcoat) inspired the search syntax and the failure details.

TestUI is available under the [MIT license](LICENSE). The licenses of the components it contains are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
