# 6. One tool package per system, published without an API key

Status: accepted

## Context

`dotnet testui` must be one command on every system, but it contains a different application on each: WinUI on Windows, Avalonia elsewhere, with native libraries. Publishing to NuGet.org usually needs an API key, which can leak and must be renewed.

| Option for the content | For | Against |
| --- | --- | --- |
| One package with everything | Simple | More than 150 MB for everyone |
| One package per system, and a small main package | Each user downloads one application. Supported by .NET 10 | Needs the .NET 10 SDK. Seven packages |
| Separate tools, such as `testui-win` | Works with older SDKs | Users must choose |

| Option for publishing | For | Against |
| --- | --- | --- |
| API key as a secret | Works everywhere | Long-lived secret |
| Trusted publishing | Nothing to steal or renew. Bound to one workflow | Setup on NuGet.org |

## Decision

- One package per system and a main package, `dotnet-testui`, that refers to them. `eng/pack.cs` creates them one after the other, on Windows.
- A version tag starts the release workflow. The tag is the only source of the version.
- The packages are created once, tested as configured in the release workflow, and published unchanged through trusted publishing.

## Consequences

- Users need the .NET 10 SDK, which TestUI needs anyway.
- A failed release smoke check stops publication. The macOS release smoke check is currently skipped; CI checks macOS separately.
- The packages are not signed by us. Windows Smart App Control can block them. A certificate can be added to the pack job later.
