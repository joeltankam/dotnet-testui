# 4. WinUI 3 on Windows, Avalonia elsewhere

Status: accepted

## Context

TestUI must feel native on each system. No .NET framework offers native controls on Windows, macOS and Linux.

| Option | For | Against |
| --- | --- | --- |
| Avalonia only | One set of views, MIT license | Draws its own controls |
| WinUI 3 and Avalonia | Native on Windows, good elsewhere | Two sets of views |
| One native app per system | Best result | Three languages and three apps |
| Web page in a native window | One set of views | Does not feel native, larger |

## Decision

Use WinUI 3 on Windows and Avalonia on macOS and Linux. Avalonia also runs on Windows as a fallback. Both use the same view models.

## Consequences

- Every visual feature is built twice. Views must stay thin.
- WinUI builds only on Windows. Elsewhere its project compiles to an empty library, so `dotnet build` works everywhere.
- Commercial Avalonia controls are not used.
