# Changelog

All notable changes to TestUI are listed here. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- The `dotnet testui` command, which takes the arguments of `dotnet test`.
- A native window on Windows (WinUI 3), and on macOS and Linux (Avalonia), with light and dark themes.
- One tree with every test, its live status and its duration.
- Solutions, projects and test assemblies can be opened from the command line, a dialog, a drop or the list of recent files.
- Run all, run selected, run failed, run until failure, repeat, stop and force stop.
- Details of a test: message, comparison of expected and actual values, source code, stack trace with links, and output.
- Search by text, status, category, class, namespace and project.
- Grouping by namespace, class or category, and sorting by name or duration.
- Source files open in Visual Studio, Visual Studio Code, Cursor or Rider.
- Support for NUnit, MSTest, xUnit v3 and TUnit on Microsoft.Testing.Platform, and for VSTest.

[Unreleased]: https://github.com/joeltankam/dotnet-testui/commits/master
