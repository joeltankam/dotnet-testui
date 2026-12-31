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

## Why JSON-RPC is not enough

**VSTest projects do not have it.** JSON-RPC is a feature of MTP test applications. VSTest is still the default of `dotnet test`. For its projects, the logger and data collector are not a fallback: they are the main path.

**Some requests only make sense to `dotnet test`.** With JSON-RPC, TestUI starts the test application itself, so whatever the SDK does around it is lost unless TestUI does the same:

- options that the SDK handles and never gives to the test application;
- projects that change how they are started, through run properties or a launch profile;
- options that a framework ignores in server mode. TUnit ignores `--treenode-filter` on the command line, for example. TestUI handles that one, but there may be others.

Running the wrong tests is worse than using a slower path. In these cases the relay lets the real `dotnet test` do the work, and only listens.

**The relay is the weaker case.** Most MTP runs should never need it, and it depends on a protocol that belongs to the SDK. It is therefore the last choice, isolated in one backend and one small program. If JSON-RPC proves sufficient in practice, both can be deleted without touching anything else.

## Consequences

- MTP tests normally do not run through `dotnet test` itself. Unknown arguments are passed to the test application, as `dotnet test` does.
- A platform change affects one backend.
- Test output arrives when a test ends, because the platforms report it that way.
- With `dotnet test`, stopping ends the processes at once. Only JSON-RPC lets the current tests finish.
- With `dotnet test`, the chosen tests are part of the command line, whose length is limited. JSON-RPC has no such limit.
