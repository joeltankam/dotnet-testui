# TestUI

[![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)

A desktop app to explore and run .NET tests, started with the arguments of `dotnet test`.

> [!IMPORTANT]
> TestUI is in early development. There is no release yet, and anything can change.

## What it does

- Shows your tests in a tree, with live status, duration, output and failures.
- Runs all tests or the ones you select, and stops them.
- Opens solutions, projects and built test assemblies.
- Uses the official test platforms to find and run tests. It has no test engine of its own and adds nothing to your projects.

It uses WinUI 3 on Windows and [Avalonia](https://avaloniaui.net) on macOS and Linux.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Build

```sh
dotnet build
dotnet test
```

## Repository layout

```text
src/       application and library projects
tests/     test projects
samples/   small test projects used by the integration tests
docs/      architecture and decision records
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md), the [documentation](docs/README.md) and the [security policy](SECURITY.md).

## License

[MIT](LICENSE)
