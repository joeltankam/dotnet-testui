# Questions and answers

## Does it run my tests differently from `dotnet test`?

The same platforms run them. For most projects on Microsoft.Testing.Platform, TestUI starts your test application and talks to it through the protocol made for test windows. For VSTest projects, and for options that only the SDK understands, it runs `dotnet test` and listens. [ADR 2](../adr/0002-test-backends.md) has the details and the reasons.

## Does it change my projects?

No. It adds no package, file or setting to them. It keeps its own settings in your user profile.

## Does it send data?

No. TestUI has no telemetry. The .NET SDK, which builds your code, has [its own](https://learn.microsoft.com/dotnet/core/tools/telemetry).

## Can I use it in CI?

It is made for people. Use `dotnet test` in CI: it has the same arguments, and an exit code for failed tests.

## Why two user interfaces?

Because each system has its own look. WinUI 3 gives Windows 11 its real controls and materials, but exists only on Windows. Avalonia serves macOS and Linux. Everything except the views is shared, so both behave the same. See [ADR 4](../adr/0004-ui-frameworks.md).

## Why does the output appear only at the end of a test?

The platforms report it that way. The status of a test is live, its output is not.

## What is planned?

[Upcoming features](../reference/upcoming-features.md) compares what you can do today with what we would like to add. [Session tabs](../how-to/run-tests.md#work-in-several-sessions) and [TRX import](../how-to/open-tests.md) already work.

## How does it compare to other tools?

- **Your IDE** already has a good test window. TestUI is for work outside of it, and for looking at any repository without opening the IDE.
- **[Labcoat](https://github.com/eriklieben/labcoat)** is also a .NET tool. It runs in the browser and offers more analysis, such as history, flaky tests and coverage. TestUI is a native window, takes the arguments of `dotnet test`, and also runs VSTest projects.
- **`dotnet test`** is the right choice for scripts.
