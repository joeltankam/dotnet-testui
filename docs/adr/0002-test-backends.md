# 2. Use the official platforms through replaceable backends

Status: accepted

## Context

TestUI must not contain a test engine. It needs live progress, test ids, output and the ability to run chosen tests. .NET has two test platforms, and each offers several ways in.

| Option | For | Against |
| --- | --- | --- |
| MTP server mode (JSON-RPC) | Public, versioned, made for test user interfaces. Works on an assembly alone | Starts the test application directly, so `dotnet test` arguments must be mapped |
| `dotnet test` with a relay process | Exact behavior of `dotnet test` | The pipe protocol belongs to the SDK and can change. Needs a project |
| `dotnet test` with a VSTest logger and data collector | Public extension points | Two event streams to join |
| `dotnet test` with TRX files | Very stable | No live progress |
| VSTest TranslationLayer | Official API for IDEs | Bypasses `dotnet test`, larger dependency |
| Reading console output | Nothing to install | Fragile, localized, incomplete |

## Decision

Define one backend interface in the engine: find tests, run tests. Provide:

1. JSON-RPC for MTP.
2. The relay for MTP, used when JSON-RPC cannot serve a request.
3. The logger and data collector for VSTest.

Building always goes through the .NET CLI. The execution log names the backend that was used, and why.

## Consequences

- MTP tests normally do not run through `dotnet test` itself. Unknown arguments are passed to the test application, as `dotnet test` does.
- A platform change affects one backend.
- Test output arrives when a test ends, because the platforms report it that way.
